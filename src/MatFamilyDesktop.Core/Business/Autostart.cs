using System.Runtime.Versioning;
using System.Security;
using Microsoft.Win32;

namespace MatFamilyDesktop.Core.Business;

/// <summary>Starts MatFamily when the person signs in, without a window. Windows: a value under Run of the user; macOS: a launch agent; Linux: ~/.config/autostart.</summary>
public sealed class Autostart(string executable, string? place = null)
{
    public const string Argument = "--background";
    private const string Label = "info.schmoldt.matfamily.desktop";
    // Tests name a place of their own.
    private string RunKey => place ?? @"Software\Microsoft\Windows\CurrentVersion\Run";
    private string AgentFile => Path.Combine(place ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "LaunchAgents"), Label + ".plist");

    public bool IsOn => OperatingSystem.IsWindows() ? ReadValue() : File.Exists(OperatingSystem.IsLinux() && place is null ? LinuxApp.AutostartFile("MatFamily") : AgentFile);

    public void Set(bool isOn)
    {
        if (OperatingSystem.IsWindows()) WriteValue(isOn);
        else if (OperatingSystem.IsLinux() && place is null)
        {
            if (isOn) LinuxApp.WriteAutostart("MatFamily", executable, Argument);
            else LinuxApp.RemoveAutostart("MatFamily");
        }
        else if (isOn)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(AgentFile)!);
            File.WriteAllText(AgentFile, $"""
                <?xml version="1.0" encoding="UTF-8"?>
                <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
                <plist version="1.0">
                <dict>
                  <key>Label</key><string>{Label}</string>
                  <key>ProgramArguments</key><array><string>{SecurityElement.Escape(executable)}</string><string>{Argument}</string></array>
                  <key>RunAtLoad</key><true/>
                  <key>ProcessType</key><string>Interactive</string>
                </dict>
                </plist>
                """);
        }
        else File.Delete(AgentFile);
    }

    [SupportedOSPlatform("windows")]
    private bool ReadValue()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue("MatFamily") is string { Length: > 0 };
    }

    [SupportedOSPlatform("windows")]
    private void WriteValue(bool isOn)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (isOn) key.SetValue("MatFamily", $"\"{executable}\" {Argument}");
        else key.DeleteValue("MatFamily", throwOnMissingValue: false);
    }
}
