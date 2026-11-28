using System;
using System.IO;

namespace MoonUI.Services;

public static class AppStoragePaths
{
    public static string MoonUiAppDataDirectory
    {
        get
        {
            var dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "MoonUI");
            Directory.CreateDirectory(dir);
            return dir;
        }
    }

    public static string CredentialsFilePath =>
        Path.Combine(MoonUiAppDataDirectory, "credentials.json");

    public static string TokenStoreDirectory =>
        Path.Combine(MoonUiAppDataDirectory, "token.json");
}