using System.Reflection;
using System.Windows.Automation;

namespace NextcloudWidget.App;

internal sealed class AboutDialog : WidgetDialog
{
    private const string FallbackCopyright = "Copyright © 2026 ywyz";
    internal const string CopyrightNotice =
        "本软件由 ywyz 独立开发，用于在 Windows 上管理 Nextcloud 待办和阅读邮件。Nextcloud 是 Nextcloud GmbH 的商标。";
    internal const string Disclaimer =
        "本软件按现状提供。开发者无法保证每次同步都能成功，也无法保证软件适用于所有服务器配置。请备份重要数据，尤其是在断开账户前，请先确认离线修改已同步。对于因使用本软件造成的数据丢失或其他损失，开发者仅在适用法律允许的范围内免责。";
    internal const string UpdateInstructions =
        "小窗每天自动检查一次稳定版。你也可以点击「检查更新」立即检查。点击「查看更新说明」可阅读每个版本的新增功能、修复内容和升级注意事项。";

    internal AboutDialog(Window owner)
        : base(owner, "关于", 460, Math.Min(520, SystemParameters.WorkArea.Height))
    {
        AutomationProperties.SetAutomationId(this, "AboutDialog");
        Section("版权说明", CopyrightLine() + CopyrightNotice);
        Section("免责声明", Disclaimer);
        var close = ActionButton("关闭", (_, _) => Close());
        close.IsCancel = close.IsDefault = true;
        Loaded += (_, _) => close.Focus();
    }

    private static string CopyrightLine()
    {
        string value = typeof(AboutDialog).Assembly.GetCustomAttribute<AssemblyCopyrightAttribute>()?.Copyright?.Trim()
            ?? FallbackCopyright;
        return value.TrimEnd('。', '.') + "。";
    }

    private void Section(string heading, string body)
    {
        var title = Text(heading, 16);
        title.FontWeight = FontWeights.SemiBold;
        Fields.Children.Add(title);
        Fields.Children.Add(Text(body));
    }
}
