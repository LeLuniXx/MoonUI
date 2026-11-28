using System;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace MoonUI.ViewModels;

public enum IslandDrawerMode
{
    None,
    Timer,
    Stash,
    Calendar,
    Results
}

public partial class MainWindowViewModel : ObservableObject
{
    public MainWindowViewModel()
    {
        _remainingTime = TimeSpan.FromMinutes(_timerMinutes);
        _timerDisplay = FormatTime(_remainingTime);
    }

    [ObservableProperty]
    private bool _isExpanded;

    [ObservableProperty]
    private IslandDrawerMode _activeDrawer = IslandDrawerMode.None;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private int _timerMinutes = 5;

    [ObservableProperty]
    private TimeSpan _remainingTime;

    [ObservableProperty]
    private string _timerDisplay = "05:00";

    [ObservableProperty]
    private bool _isTimerRunning;

    [ObservableProperty]
    private bool _showCollapsedTimer;

    partial void OnTimerMinutesChanged(int value)
    {
        if (IsTimerRunning) return;
        _remainingTime = TimeSpan.FromMinutes(value);
        TimerDisplay = FormatTime(_remainingTime);
    }

    public void SetRemainingTime(TimeSpan value)
    {
        RemainingTime = value;
        TimerDisplay = FormatTime(value);
    }

    public void ResetTimerState()
    {
        IsTimerRunning = false;
        ShowCollapsedTimer = false;
        RemainingTime = TimeSpan.FromMinutes(TimerMinutes);
        TimerDisplay = FormatTime(RemainingTime);
    }

    [RelayCommand]
    private void IncrementTimerMinutes()
    {
        if (IsTimerRunning || TimerMinutes >= 180) return;
        TimerMinutes++;
    }

    [RelayCommand]
    private void DecrementTimerMinutes()
    {
        if (IsTimerRunning || TimerMinutes <= 1) return;
        TimerMinutes--;
    }

    public static string FormatTime(TimeSpan span) =>
        $"{(int)span.TotalMinutes:D2}:{span.Seconds:D2}";
}