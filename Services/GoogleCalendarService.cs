using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Google.Apis.Auth.OAuth2;
using Google.Apis.Calendar.v3;
using Google.Apis.Calendar.v3.Data;
using Google.Apis.Services;
using Google.Apis.Util.Store;

namespace MoonUI.Services;

public sealed class GoogleCalendarService
{
    private static readonly string[] Scopes = [CalendarService.Scope.CalendarReadonly];
    private const string ApplicationName = "MoonUI";

    private static readonly string AppDataDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        ApplicationName
    );

    private static readonly string DefaultCredentialsPath = Path.Combine(
        AppDataDirectory,
        "credentials.json"
    );

    private static readonly string TokenDirectory = Path.Combine(
        AppDataDirectory,
        "tokens"
    );

    /// <summary>
    /// Holt alle Termine für den Monatskalender inkl. intelligenter Pastell-Kategorisierung.
    /// </summary>
    public async Task<Dictionary<DateTime, List<CalendarEventDetail>>> GetMonthEventsAsync(
        DateTime startDate,
        DateTime endDate,
        CancellationToken cancellationToken = default)
    {
        var map = new Dictionary<DateTime, List<CalendarEventDetail>>();

        try
        {
            var credential = await TryAuthorizeAsync(cancellationToken);
            if (credential is null)
            {
                return map;
            }

            using var service = new CalendarService(new BaseClientService.Initializer
            {
                HttpClientInitializer = credential,
                ApplicationName = ApplicationName,
            });

            var calendarIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "primary" };

            try
            {
                var calListRequest = service.CalendarList.List();
                calListRequest.MinAccessRole = CalendarListResource.ListRequest.MinAccessRoleEnum.Reader;
                var calList = await calListRequest.ExecuteAsync(cancellationToken);

                if (calList.Items != null)
                {
                    foreach (var cal in calList.Items)
                    {
                        if ((cal.Selected == true || cal.Primary == true) && !string.IsNullOrWhiteSpace(cal.Id))
                        {
                            calendarIds.Add(cal.Id);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Kalenderliste-Fallback: {ex.Message}");
            }

            var seenEventKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (string calId in calendarIds)
            {
                if (cancellationToken.IsCancellationRequested) break;

                string? pageToken = null;

                do
                {
                    var request = service.Events.List(calId);
                    request.TimeMinDateTimeOffset = new DateTimeOffset(startDate.Date);
                    request.TimeMaxDateTimeOffset = new DateTimeOffset(endDate.Date.AddDays(1).AddTicks(-1));
                    request.ShowDeleted = false;
                    request.SingleEvents = true;
                    request.OrderBy = EventsResource.ListRequest.OrderByEnum.StartTime;
                    request.MaxResults = 250;
                    request.PageToken = pageToken;

                    Events events;
                    try
                    {
                        events = await request.ExecuteAsync(cancellationToken);
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine($"Abruffehler ({calId}): {ex.Message}");
                        break;
                    }

                    if (events.Items != null)
                    {
                        foreach (var ev in events.Items)
                        {
                            if (ev.Status == "cancelled") continue;

                            DateTime startDay;
                            DateTime endDay;
                            string timeStr;

                            if (ev.Start.DateTimeDateTimeOffset.HasValue)
                            {
                                var localStart = ev.Start.DateTimeDateTimeOffset.Value.ToLocalTime();
                                startDay = localStart.Date;
                                timeStr = localStart.ToString("HH:mm");

                                var localEnd = ev.End.DateTimeDateTimeOffset?.ToLocalTime();
                                endDay = localEnd?.Date ?? startDay;
                                if (localEnd.HasValue && localEnd.Value.TimeOfDay > TimeSpan.Zero)
                                {
                                    endDay = endDay.AddDays(1);
                                }
                            }
                            else if (DateTime.TryParse(ev.Start.Date, out var allDayStart))
                            {
                                startDay = allDayStart.Date;
                                timeStr = "Ganztägig";

                                if (DateTime.TryParse(ev.End.Date, out var allDayEnd))
                                {
                                    endDay = allDayEnd.Date;
                                }
                                else
                                {
                                    endDay = startDay.AddDays(1);
                                }
                            }
                            else
                            {
                                continue;
                            }

                            if (endDay <= startDay) endDay = startDay.AddDays(1);

                            string summary = string.IsNullOrWhiteSpace(ev.Summary) ? "Termin" : ev.Summary;
                            string eventKey = $"{startDay:yyyyMMdd}_{summary}";
                            if (!seenEventKeys.Add(eventKey)) continue;

                            var category = CategorizeEvent(summary, ev.ColorId);

                            var detail = new CalendarEventDetail
                            {
                                Title = summary,
                                TimeStr = timeStr,
                                Category = category,
                                Link = ev.HtmlLink ?? string.Empty
                            };

                            for (DateTime d = startDay; d < endDay && d <= endDate; d = d.AddDays(1))
                            {
                                if (d >= startDate)
                                {
                                    if (!map.TryGetValue(d, out var list))
                                    {
                                        list = [];
                                        map[d] = list;
                                    }
                                    list.Add(detail);
                                }
                            }
                        }
                    }

                    pageToken = events.NextPageToken;
                }
                while (!string.IsNullOrEmpty(pageToken) && !cancellationToken.IsCancellationRequested);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            Debug.WriteLine($"GetMonthEventsAsync Fehler: {ex.Message}");
        }

        return map;
    }

    public static EventCategory CategorizeEvent(string summary, string? colorId)
    {
        if (!string.IsNullOrEmpty(colorId))
        {
            switch (colorId)
            {
                case "4": // Flamingo
                case "11": // Tomato
                    return EventCategory.Personal;
                case "5": // Banana
                case "6": // Tangerine
                    return EventCategory.Work;
                case "2": // Sage
                case "10": // Basil
                    return EventCategory.Health;
                case "1": // Lavender
                case "7": // Peacock
                case "9": // Blueberry
                    return EventCategory.Study;
            }
        }

        string s = summary.ToLowerInvariant();

        if (s.Contains("meeting") || s.Contains("arbeit") || s.Contains("work") || s.Contains("call") ||
            s.Contains("sync") || s.Contains("daily") || s.Contains("standup") || s.Contains("review") ||
            s.Contains("projekt") || s.Contains("kunde") || s.Contains("office") || s.Contains("büro") ||
            s.Contains("interview") || s.Contains("deadline") || s.Contains("task") || s.Contains("job"))
        {
            return EventCategory.Work;
        }

        if (s.Contains("geburtstag") || s.Contains("party") || s.Contains("feier") || s.Contains("urlaub") ||
            s.Contains("vacation") || s.Contains("privat") || s.Contains("dinner") || s.Contains("essen") ||
            s.Contains("kino") || s.Contains("treffen") || s.Contains("familie") || s.Contains("freunde") ||
            s.Contains("date") || s.Contains("holiday") || s.Contains("reisen"))
        {
            return EventCategory.Personal;
        }

        if (s.Contains("sport") || s.Contains("gym") || s.Contains("fitness") || s.Contains("training") ||
            s.Contains("workout") || s.Contains("lauf") || s.Contains("arzt") || s.Contains("doctor") ||
            s.Contains("zahnarzt") || s.Contains("gesundheit") || s.Contains("yoga") || s.Contains("spaziergang"))
        {
            return EventCategory.Health;
        }

        if (s.Contains("uni") || s.Contains("studium") || s.Contains("vorlesung") || s.Contains("kurs") ||
            s.Contains("lernen") || s.Contains("prüfung") || s.Contains("exam") || s.Contains("code") ||
            s.Contains("focus") || s.Contains("buch") || s.Contains("schule"))
        {
            return EventCategory.Study;
        }

        return EventCategory.Default;
    }

    public async Task<List<string>> GetUpcomingEventsAsync(CancellationToken cancellationToken = default)
    {
        var cards = await GetUpcomingEventCardsAsync(3, cancellationToken);
        var list = new List<string>();

        foreach (var card in cards)
        {
            if (!card.IsEmpty)
            {
                list.Add($"{card.Title} ({card.DateDisplay} {card.TimeDisplay})");
            }
        }

        if (list.Count == 0)
        {
            list.Add("Keine anstehenden Termine");
        }

        return list;
    }

    public async Task<List<CalendarEventItem>> GetUpcomingEventCardsAsync(int count = 3, CancellationToken cancellationToken = default)
    {
        var cards = new List<CalendarEventItem>();

        try
        {
            var credential = await TryAuthorizeAsync(cancellationToken);
            if (credential is null)
            {
                cards.Add(new CalendarEventItem
                {
                    Title = "credentials.json fehlt",
                    DateDisplay = "Setup nötig",
                    TimeDisplay = "%AppData%\\MoonUI",
                    Location = "Datei ablegen",
                    AccentColorHex = "#FFE74C3C",
                    IsEmpty = true
                });
                PadPlaceholderCards(cards, count);
                return cards;
            }

            using var service = new CalendarService(new BaseClientService.Initializer
            {
                HttpClientInitializer = credential,
                ApplicationName = ApplicationName,
            });

            var request = service.Events.List("primary");
            request.TimeMinDateTimeOffset = DateTimeOffset.Now;
            request.ShowDeleted = false;
            request.SingleEvents = true;
            request.OrderBy = EventsResource.ListRequest.OrderByEnum.StartTime;
            request.MaxResults = count;

            Events events = await request.ExecuteAsync(cancellationToken);

            if (events.Items is { Count: > 0 })
            {
                foreach (var ev in events.Items)
                {
                    DateTime eventDate;
                    string dateDisplay;
                    string timeDisplay;
                    string accentColor;

                    if (ev.Start.DateTimeDateTimeOffset.HasValue)
                    {
                        var localStart = ev.Start.DateTimeDateTimeOffset.Value.ToLocalTime();
                        eventDate = localStart.DateTime;
                        string startStr = localStart.ToString("HH:mm");
                        string endStr = ev.End.DateTimeDateTimeOffset?.ToLocalTime().ToString("HH:mm") ?? "";
                        timeDisplay = string.IsNullOrEmpty(endStr) || endStr == startStr ? startStr : $"{startStr} – {endStr}";
                    }
                    else if (DateTime.TryParse(ev.Start.Date, out var allDayDate))
                    {
                        eventDate = allDayDate;
                        timeDisplay = "Ganztägig";
                    }
                    else
                    {
                        eventDate = DateTime.Today;
                        timeDisplay = "Termin";
                    }

                    int dayDiff = (eventDate.Date - DateTime.Today).Days;

                    if (dayDiff == 0)
                    {
                        dateDisplay = "Heute";
                        accentColor = "#FF00E676";
                    }
                    else if (dayDiff == 1)
                    {
                        dateDisplay = "Morgen";
                        accentColor = "#FF3498DB";
                    }
                    else if (dayDiff > 1 && dayDiff < 7)
                    {
                        dateDisplay = eventDate.ToString("dddd", new CultureInfo("de-DE"));
                        accentColor = "#FF9B59B6";
                    }
                    else
                    {
                        dateDisplay = eventDate.ToString("dd. MMM", new CultureInfo("de-DE"));
                        accentColor = "#FFE67E22";
                    }

                    cards.Add(new CalendarEventItem
                    {
                        Title = string.IsNullOrWhiteSpace(ev.Summary) ? "Ohne Titel" : ev.Summary,
                        DateDisplay = dateDisplay,
                        TimeDisplay = timeDisplay,
                        Location = ev.Location ?? "Google Kalender",
                        Link = ev.HtmlLink ?? string.Empty,
                        AccentColorHex = accentColor,
                        IsEmpty = false
                    });
                }
            }

            PadPlaceholderCards(cards, count);
        }
        catch
        {
            PadPlaceholderCards(cards, count);
        }

        return cards;
    }

    private static async Task<UserCredential?> TryAuthorizeAsync(CancellationToken cancellationToken)
    {
        string? credentialsPath = ResolveCredentialsPath();
        if (string.IsNullOrWhiteSpace(credentialsPath) || !File.Exists(credentialsPath))
        {
            Debug.WriteLine($"credentials.json fehlt. Erwartet unter: {DefaultCredentialsPath}");
            return null;
        }

        Directory.CreateDirectory(TokenDirectory);

        await using var stream = new FileStream(credentialsPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        return await GoogleWebAuthorizationBroker.AuthorizeAsync(
            GoogleClientSecrets.FromStream(stream).Secrets,
            Scopes,
            "user",
            cancellationToken,
            new FileDataStore(TokenDirectory, true));
    }

    private static string? ResolveCredentialsPath()
    {
        if (File.Exists(DefaultCredentialsPath))
        {
            return DefaultCredentialsPath;
        }

        string baseDirPath = Path.Combine(AppContext.BaseDirectory, "credentials.json");
        if (File.Exists(baseDirPath))
        {
            return baseDirPath;
        }

        if (File.Exists("credentials.json"))
        {
            return "credentials.json";
        }

        return null;
    }

    private static void PadPlaceholderCards(List<CalendarEventItem> cards, int targetCount)
    {
        while (cards.Count < targetCount)
        {
            cards.Add(new CalendarEventItem
            {
                Title = cards.Count == 0 ? "Keine anstehenden Termine" : "Kein weiterer Termin",
                DateDisplay = "Frei",
                TimeDisplay = "—",
                Location = "Kalender leer",
                AccentColorHex = "#FF3E434D",
                IsEmpty = true
            });
        }
    }
}