using System.Globalization;
using Mindweave.Application.Startup;
using static Mindweave.Application.Languages.Bilingual;

namespace Mindweave.Desktop.Text;

// Erasing all data, a reset to first launch (requirements v0.38 §10.8, design diagnostics-and-upkeep.md §2.4.1).
public static partial class UiText
{
    public static string EraseAllButton => T("Erase all data…", "清除全部数据…");

    public static string EraseAllIntro => T("Everything, keys included, back to first launch.", "移除全部数据和密钥，回到第一次启动时的样子。");

    /// <summary>The action's name, which the user types to confirm, in the interface language.</summary>
    public static string EraseAllName => T("Erase all data", "清除全部数据");

    public static string EraseAllTitle => T("Erase all data?", "清除全部数据？");

    public static string EraseAllChecking => T("Looking at what Mindweave keeps on this computer…", "正在查看 Mindweave 在这台电脑上保存的内容……");

    public static string EraseAllGoesHeading => T("This removes from this computer:", "将从这台电脑上移除：");

    public static string EraseAllData(long bytes) => T(
        string.Format(Culture, "Every workspace with its conversations, summaries and attachments, and the settings kept with them ({0})", FormatSize(bytes)),
        string.Format(CultureInfo.CurrentCulture, "所有工作区及其中的会话、总结和附件，以及随数据保存的设置（{0}）", FormatSize(bytes)));

    public static string EraseAllBackups(int backups, long bytes) => backups == 0
        ? T("Backups: none", "备份：无")
        : T(
            string.Format(Culture, "{0}, with their attachment copies ({1})", Plural(backups, "backup", "backups"), FormatSize(bytes)),
            string.Format(CultureInfo.CurrentCulture, "{0} 份备份及其中的附件原件（{1}）", backups, FormatSize(bytes)));

    public static string EraseAllLog(long bytes) => T(
        string.Format(Culture, "The log ({0})", FormatSize(bytes)),
        string.Format(CultureInfo.CurrentCulture, "日志（{0}）", FormatSize(bytes)));

    /// <summary>The keys line; null count: the key store did not answer when the dialog opened.</summary>
    public static string EraseAllKeys(int? keys) => keys is not { } count
        ? T("Every key Mindweave saved in the system’s key store (it didn’t answer just now; it’s asked again when you erase)", "Mindweave 保存在系统钥匙串中的所有密钥（钥匙串刚才没有响应，清除时会再试）")
        : T(
            string.Format(Culture, "{0} Mindweave saved in the system’s key store", Plural(count, "key", "keys")),
            string.Format(CultureInfo.CurrentCulture, "Mindweave 保存在系统钥匙串中的 {0} 个密钥", count));

    /// <summary>
    /// What the erase does not reach. The copies the daily build's script keeps are named only in a build that script
    /// stamped (<see cref="ViewModels.EraseAllOptions"/>); a build for others presents itself only as Mindweave. The
    /// clause names neither the script nor its channel, since every build's library holds it and scripts/release.sh
    /// refuses development names in the strings of Mindweave's libraries.
    /// </summary>
    public static string EraseAllNotReached(bool scriptKeepsCopies) => scriptKeepsCopies
        ? T(
            "This can’t be undone. It doesn’t reach copies made outside Mindweave: Time Machine or File History, synced folders, files you shared or exported, or the copies the script that made this build keeps. On a solid-state disk, the old blocks of a deleted file can’t be overwritten on request.",
            "此操作无法撤销。它不涉及 Mindweave 之外的副本：时间机器或文件历史记录、同步文件夹、你分享或导出的文件，以及构建此程序的脚本保留的副本。在固态硬盘上，已删除文件的旧数据块无法按要求覆盖。")
        : T(
            "This can’t be undone. It doesn’t reach copies made outside Mindweave: Time Machine or File History, synced folders, or files you shared or exported. On a solid-state disk, the old blocks of a deleted file can’t be overwritten on request.",
            "此操作无法撤销。它不涉及 Mindweave 之外的副本：时间机器或文件历史记录、同步文件夹，以及你分享或导出的文件。在固态硬盘上，已删除文件的旧数据块无法按要求覆盖。");

    public static string EraseAllSaveBackupFirst => T("Save a manual backup first…", "先保存手动备份…");

    public static string EraseAllTypeName => T(
        string.Format(Culture, "Type “{0}” to confirm", "Erase all data"),
        string.Format(CultureInfo.CurrentCulture, "输入“{0}”以确认", "清除全部数据"));

    public static string EraseAllConfirm => T("Erase all", "全部清除");

    public static string EraseAllKeysLocked => T(
        "The system’s key store didn’t answer, so nothing was removed. Unlock it, then try again.",
        "系统钥匙串没有响应，因此没有移除任何内容。请解锁后重试。");

    public static string EraseAllMoveFailed(string path) => T(
        string.Format(Culture, "Couldn’t erase all data: {0} is in use or can’t be moved. Your data is as it was, but the saved keys were already removed; enter them again or try erasing again.", Path.GetFileName(path)),
        string.Format(CultureInfo.CurrentCulture, "没能清除全部数据：{0} 正被占用或无法移动。数据保持原样，但保存的密钥已经移除；可重新输入密钥，或再次清除。", Path.GetFileName(path)));

    public static string EraseAllTaskTitle => T("Tasks need to stop before erasing all data", "清除全部数据前需要停止任务");

    public static string EraseAllTaskConfirm => T("Stop and erase all", "停止并全部清除");

    public static string EraseAllSaving => T("Stopping tasks and saving…", "正在停止任务并保存……");

    public static string EraseAllRunning => T("Erasing all data…", "正在清除全部数据……");

    public static string EraseAllSaveFailedBody => T(
        "A draft or the final state of an answer couldn’t be written; the content is still kept in the app. Nothing is erased until writing succeeds, and stopped tasks won’t resume on their own.",
        "草稿或回答的结束状态没能写入，内容仍保留在程序里。写入成功前不会清除；已停止的任务不会自动恢复。");

    /// <summary>The reset's running-task prompt, naming user answers and summaries separately, as the exit prompt does.</summary>
    public static string EraseAllWithUnfinished(int answers, int summaries)
    {
        var parts = new List<string>(2);
        if (answers > 0)
        {
            parts.Add(T(Plural(answers, "answer", "answers"), string.Format(CultureInfo.CurrentCulture, "{0} 个回答", answers)));
        }

        if (summaries > 0)
        {
            parts.Add(T(Plural(summaries, "summary", "summaries"), string.Format(CultureInfo.CurrentCulture, "{0} 个总结", summaries)));
        }

        var single = answers + summaries == 1;
        return T(
            string.Join(" and ", parts) + (single ? " isn’t" : " aren’t") + " finished yet. Erasing all data stops " + (single ? "it" : "them") + " first; then everything goes.",
            string.Format(CultureInfo.CurrentCulture, "{0}还没有完成。清除全部数据前会先停止，然后全部移除。", string.Join('、', parts)));
    }

    /// <summary>The dialog's list of what goes.</summary>
    public static IReadOnlyList<string> EraseAllGoes(EraseAllPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        return
        [
            EraseAllData(plan.Contents.DatabaseBytes + plan.Contents.AttachmentBytes),
            EraseAllBackups(plan.Contents.Backups, plan.Contents.BackupBytes),
            EraseAllLog(plan.Contents.LogBytes),
            EraseAllKeys(plan.Keys),
        ];
    }
}
