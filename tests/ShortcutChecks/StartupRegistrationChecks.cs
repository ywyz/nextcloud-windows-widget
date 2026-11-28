using Microsoft.Win32;
using NextcloudWidget.App;
using NextcloudWidget.Updates;

internal static class StartupRegistrationChecks
{
    internal static void Run(string root)
    {
        string fixture = @"Software\NextcloudWidget.StartupChecks." + Guid.NewGuid().ToString("N");
        string originalPath = StartupRegistration.RunKeyPath;
        string first = Executable(root, "Program Files", "Nextcloud 小窗");
        string moved = Executable(root, "Moved 位置");
        string alternate = Executable(root, "Portable 副本");
        string orphan = Executable(root, "Removed 位置");
        string renamed = Path.Combine(root, "Removed 位置", "NextcloudWidget.exe");
        string allowed = LongExecutable(root, 260);
        string rejected = LongExecutable(root, 261);
        try
        {
            StartupRegistration.RunKeyPath = fixture;
            Create(first);
            Create(moved);
            Create(alternate);

            Check(!StartupRegistration.IsEnabled(first), "login startup is off by default");
            Check(!KeyExists(fixture), "reading login startup does not create the Run key");
            StartupRegistration.SetEnabled(first, false);
            StartupRegistration.Retarget(first, moved);
            Check(!KeyExists(fixture), "disable and retarget do not create the Run key");

            StartupRegistration.SetEnabled(first, true);
            Check(StartupRegistration.IsEnabled(first), "enables login startup for the exact executable");
            Check(Entry(fixture) is { Kind: RegistryValueKind.String, Data: string data } && data == Quote(first),
                "stores the quoted full path as REG_SZ without arguments");
            string[] names = ValueNames(fixture);
            Check(names.Length == 1 && names[0] == StartupRegistration.ValueName,
                "stores only the named NextcloudWidget value");
            StartupRegistration.SetEnabled(first, true);
            Check(Entry(fixture)?.Data as string == Quote(first), "enabling an enabled entry is idempotent");

            StartupRegistration.Retarget(first, moved);
            Check(!StartupRegistration.IsEnabled(first) && StartupRegistration.IsEnabled(moved) &&
                Entry(fixture)?.Data as string == Quote(moved),
                "retargets an exact owned entry after the executable moves");
            StartupRegistration.Retarget(first, alternate);
            Check(StartupRegistration.IsEnabled(moved) && !StartupRegistration.IsEnabled(alternate),
                "retarget ignores a stale old path");
            StartupRegistration.SetEnabled(moved, false);
            Check(Entry(fixture) is null, "disables only the owned login startup entry");
            StartupRegistration.SetEnabled(moved, false);
            Check(Entry(fixture) is null, "disabling an absent entry is idempotent");

            StartupRegistration.SetEnabled(alternate, true);
            Refuses(() => StartupRegistration.SetEnabled(first, true),
                "refuses to overwrite a still-present alternate copy");
            Check(StartupRegistration.IsEnabled(alternate) && !StartupRegistration.IsEnabled(first) &&
                Entry(fixture)?.Data as string == Quote(alternate),
                "the alternate copy is preserved");
            StartupRegistration.SetEnabled(first, false);
            StartupRegistration.Retarget(first, moved);
            Check(StartupRegistration.IsEnabled(alternate) && !StartupRegistration.IsEnabled(moved),
                "disable and retarget ignore the alternate copy");
            StartupRegistration.SetEnabled(alternate, false);
            Check(Entry(fixture) is null, "disables the alternate fixture");

            Write(fixture, Quote(orphan), RegistryValueKind.String);
            Check(!StartupRegistration.IsEnabled(first), "a missing old registration is not current");
            StartupRegistration.SetEnabled(first, true);
            Check(StartupRegistration.IsEnabled(first) && Entry(fixture)?.Data as string == Quote(first),
                "recovers a demonstrably missing canonical registration from the new location");
            StartupRegistration.SetEnabled(first, false);

            Write(fixture, Quote(orphan), RegistryValueKind.String);
            RefusesLength(() => StartupRegistration.SetEnabled(rejected, true),
                "rejects an overlong recovery of a missing registration");
            Check(Entry(fixture)?.Data as string == Quote(orphan),
                "a failed recovery preserves the old registration");
            StartupRegistration.SetEnabled(orphan, false);

            Preserved(fixture, first, moved, "\"C:\\Other\\Tool.exe\" --background",
                RegistryValueKind.String, "a foreign command");
            Preserved(fixture, first, moved, first, RegistryValueKind.String, "an unquoted path");
            Preserved(fixture, first, moved, Quote(first) + " --minimized",
                RegistryValueKind.String, "a command with arguments");
            Preserved(fixture, first, moved, "", RegistryValueKind.String, "an empty command");
            Preserved(fixture, first, moved, 1, RegistryValueKind.DWord, "a DWORD command");
            Preserved(fixture, first, moved, "\"%TEMP%\\NextcloudWidget-win-x64.exe\"",
                RegistryValueKind.ExpandString, "a REG_EXPAND_SZ command");
            Preserved(fixture, first, moved, Quote(first), RegistryValueKind.ExpandString,
                "a same-path REG_EXPAND_SZ command");
            Preserved(fixture, first, moved, Quote(renamed), RegistryValueKind.String,
                "a missing non-canonical filename");

            Clear(fixture);
            Check(Quote(allowed).Length == 260 && Quote(rejected).Length == 261,
                "length fixtures include both quotes at the boundary");
            StartupRegistration.SetEnabled(rejected, false);
            Check(!StartupRegistration.IsEnabled(rejected) && Entry(fixture) is null,
                "reading and disabling an unregistered overlong path are harmless");
            StartupRegistration.SetEnabled(allowed, true);
            Check(StartupRegistration.IsEnabled(allowed) && Entry(fixture)?.Data as string == Quote(allowed),
                "accepts a command of exactly 260 characters including quotes");
            RefusesLength(() => StartupRegistration.Retarget(allowed, rejected),
                "rejects a 261-character retarget");
            Check(StartupRegistration.IsEnabled(allowed) && Entry(fixture)?.Data as string == Quote(allowed),
                "a failed relocation preserves the old registration");
            StartupRegistration.SetEnabled(allowed, false);
            Check(Entry(fixture) is null, "disables a 260-character registration");
            RefusesLength(() => StartupRegistration.SetEnabled(rejected, true),
                "rejects a 261-character enable");
            Check(Entry(fixture) is null, "an overlong enable writes nothing");
        }
        finally
        {
            StartupRegistration.RunKeyPath = originalPath;
            Registry.CurrentUser.DeleteSubKeyTree(fixture, throwOnMissingSubKey: false);
        }
    }

    private static void Preserved(string fixture, string first, string moved, object value,
        RegistryValueKind kind, string name)
    {
        Write(fixture, value, kind);
        Check(!StartupRegistration.IsEnabled(first), name + " is not owned");
        Refuses(() => StartupRegistration.SetEnabled(first, true), "refuses " + name);
        StartupRegistration.SetEnabled(first, false);
        StartupRegistration.Retarget(first, moved);
        var entry = Entry(fixture);
        Check(entry?.Kind == kind && object.Equals(entry?.Data, value),
            "disable and retarget preserve " + name);
    }

    private static string Quote(string executable) => "\"" + executable + "\"";

    private static string Executable(string root, params string[] directories)
    {
        string directory = root;
        foreach (string part in directories) directory = Path.Combine(directory, part);
        return Path.Combine(directory, ReleaseInfo.Asset);
    }

    private static string LongExecutable(string root, int commandLength)
    {
        string directory = Path.Combine(root, "Long paths", commandLength.ToString());
        int pathLength = commandLength - 2;
        int fillerLength = pathLength - directory.Length - ReleaseInfo.Asset.Length - 2;
        if (fillerLength is < 1 or > 255)
            throw new InvalidOperationException("Cannot build the login startup length fixture.");
        string path = Path.Combine(directory, new string('a', fillerLength), ReleaseInfo.Asset);
        if (path.Length != pathLength)
            throw new InvalidOperationException("The login startup length fixture is not exact.");
        return path;
    }

    private static void Create(string executable)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(executable)!);
        File.WriteAllText(executable, "login startup fixture");
    }

    private static void Write(string path, object value, RegistryValueKind kind)
    {
        using var key = Registry.CurrentUser.CreateSubKey(path);
        key.SetValue(StartupRegistration.ValueName, value, kind);
    }

    private static void Clear(string path)
    {
        using var key = Registry.CurrentUser.OpenSubKey(path, writable: true);
        key?.DeleteValue(StartupRegistration.ValueName, throwOnMissingValue: false);
    }

    private static (RegistryValueKind Kind, object? Data)? Entry(string path)
    {
        using var key = Registry.CurrentUser.OpenSubKey(path, writable: false);
        if (key is null || !key.GetValueNames().Any(name =>
                string.Equals(name, StartupRegistration.ValueName, StringComparison.OrdinalIgnoreCase)))
            return null;
        return (key.GetValueKind(StartupRegistration.ValueName),
            key.GetValue(StartupRegistration.ValueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames));
    }

    private static string[] ValueNames(string path)
    {
        using var key = Registry.CurrentUser.OpenSubKey(path, writable: false);
        return key?.GetValueNames() ?? [];
    }

    private static bool KeyExists(string path)
    {
        using var key = Registry.CurrentUser.OpenSubKey(path, writable: false);
        return key is not null;
    }

    private static void Refuses(Action action, string description)
    {
        try { action(); }
        catch (InvalidOperationException ex) when (ex.Message.Contains("占用") &&
            ex.Message.Contains("设置") && ex.Message.Contains("登录 Windows 时自动启动小窗") &&
            ex.Message.Contains("关闭") && ex.Message.Contains("HKCU"))
        {
            Console.WriteLine("PASS " + description);
            return;
        }
        throw new InvalidOperationException(description);
    }

    private static void RefusesLength(Action action, string description)
    {
        try { action(); }
        catch (InvalidOperationException ex) when (ex.Message.Contains("260") && ex.Message.Contains("更短"))
        {
            Console.WriteLine("PASS " + description);
            return;
        }
        throw new InvalidOperationException(description);
    }

    private static void Check(bool value, string description)
    {
        if (!value) throw new InvalidOperationException(description);
        Console.WriteLine("PASS " + description);
    }
}
