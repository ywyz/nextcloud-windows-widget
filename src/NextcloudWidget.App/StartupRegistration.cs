using Microsoft.Win32;
using NextcloudWidget.Updates;

namespace NextcloudWidget.App;

internal static class StartupRegistration
{
    internal const string ValueName = "NextcloudWidget";
    private const int MaxCommandLength = 260;
    private const string ConflictMessage =
        "Windows 登录启动项 NextcloudWidget 已被其他程序或其他位置的小窗占用，未做修改。" +
        "请打开原位置小窗的“设置”，关闭“登录 Windows 时自动启动小窗”；如仍无法恢复，可在注册表 " +
        @"HKCU\Software\Microsoft\Windows\CurrentVersion\Run 中检查 NextcloudWidget 值。";
    internal static string RunKeyPath { get; set; } = @"Software\Microsoft\Windows\CurrentVersion\Run";

    internal static bool IsEnabled(string executable)
    {
        string command = CommandFor(executable);
        using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
        return key is not null && TryRead(key, out var kind, out string? value) &&
            kind == RegistryValueKind.String && Owns(value, command);
    }

    internal static void SetEnabled(string executable, bool enabled)
    {
        string command = CommandFor(executable);
        if (!enabled)
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
            if (key is null || !TryRead(key, out var kind, out string? value) ||
                kind != RegistryValueKind.String || !Owns(value, command)) return;
            key.DeleteValue(ValueName, throwOnMissingValue: false);
            return;
        }

        using var existing = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
        if (existing is not null)
        {
            WriteEnabled(existing, command);
            return;
        }

        ValidateNewCommand(command);
        using var created = Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);
        WriteEnabled(created, command);
    }

    internal static void Retarget(string oldExecutable, string newExecutable)
    {
        string oldCommand = CommandFor(oldExecutable);
        using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
        if (key is null || !TryRead(key, out var kind, out string? value) ||
            kind != RegistryValueKind.String || !Owns(value, oldCommand)) return;
        string newCommand = CommandFor(newExecutable);
        if (Owns(value, newCommand)) return;
        ValidateNewCommand(newCommand);
        key.SetValue(ValueName, newCommand, RegistryValueKind.String);
    }

    private static void WriteEnabled(RegistryKey key, string command)
    {
        if (TryRead(key, out var kind, out string? value))
        {
            if (kind == RegistryValueKind.String && Owns(value, command)) return;
            if (kind != RegistryValueKind.String || !IsMissingOwnedCopy(value))
                throw new InvalidOperationException(ConflictMessage);
        }
        ValidateNewCommand(command);
        key.SetValue(ValueName, command, RegistryValueKind.String);
    }

    private static void ValidateNewCommand(string command)
    {
        if (command.Length > MaxCommandLength)
            throw new InvalidOperationException(
                "程序路径过长，Windows 登录启动项最多允许 260 个字符（含两侧引号）。请选择更短的安装路径。");
    }

    private static bool IsMissingOwnedCopy(string? value)
    {
        if (string.IsNullOrEmpty(value) || value.Length < 3 || value[0] != '"' || value[^1] != '"') return false;
        string path = value[1..^1];
        if (path.Length == 0 || path.Contains('"') || path != path.Trim() ||
            !Path.IsPathFullyQualified(path)) return false;
        try
        {
            if (!string.Equals(Path.GetFullPath(path), path, StringComparison.OrdinalIgnoreCase)) return false;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
        if (!string.Equals(Path.GetFileName(path), ReleaseInfo.Asset, StringComparison.OrdinalIgnoreCase))
            return false;
        try
        {
            File.GetAttributes(path);
            return false;
        }
        catch (FileNotFoundException) { return true; }
        catch (DirectoryNotFoundException) { return true; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or
            NotSupportedException or System.Security.SecurityException)
        {
            return false;
        }
    }

    private static string CommandFor(string executable)
    {
        if (string.IsNullOrWhiteSpace(executable))
            throw new ArgumentException("无法确定小窗的启动程序。", nameof(executable));
        return "\"" + Path.GetFullPath(executable) + "\"";
    }

    private static bool Owns(string? value, string command) =>
        string.Equals(value, command, StringComparison.OrdinalIgnoreCase);

    private static bool TryRead(RegistryKey key, out RegistryValueKind kind, out string? value)
    {
        if (!key.GetValueNames().Any(name => string.Equals(name, ValueName, StringComparison.OrdinalIgnoreCase)))
        {
            kind = RegistryValueKind.Unknown;
            value = null;
            return false;
        }
        kind = key.GetValueKind(ValueName);
        value = key.GetValue(ValueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
        return true;
    }
}
