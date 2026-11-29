using System;
using System.IO;
using Microsoft.Win32;

namespace KeyGlyph.Storage;

internal static class StartupRegistration
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "KeyGlyph";

    public static string? Read()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue(ValueName) as string;
    }

    public static string Command()
    {
        string executable = Environment.ProcessPath ?? throw new IOException("Cannot locate the running KeyGlyph executable.");
        string host = $"\"{executable}\"";
        if (Path.GetFileNameWithoutExtension(executable).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            host += $" \"{typeof(StartupRegistration).Assembly.Location}\"";
        return host + " --tray";
    }

    public static void Write(string? command)
    {
        if (command is null)
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
            key?.DeleteValue(ValueName, throwOnMissingValue: false);
        }
        else
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey, writable: true);
            key.SetValue(ValueName, command, RegistryValueKind.String);
        }
    }
}
