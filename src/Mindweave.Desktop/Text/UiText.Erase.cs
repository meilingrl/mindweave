using System.Globalization;
using static Mindweave.Application.Languages.Bilingual;

namespace Mindweave.Desktop.Text;

// Erasing deleted content for good (requirements §10.8, design diagnostics-and-upkeep.md §2.4): 设置 › 数据与存储.
public static partial class UiText
{
    public static string EraseSection => T("Erase for good", "彻底清除");

    public static string EraseIntro => T(
        "Deleted content is gone from Mindweave, but a backup made before the delete still keeps it, and the database file can hold traces of it until the file is rewritten.",
        "已删除的内容在 Mindweave 中不再出现，但删除前的备份仍保留着它，数据库文件在重写之前也可能留有痕迹。");

    public static string EraseButton => T("Erase deleted content for good…", "彻底清除已删除的内容…");

    public static string EraseTitle => T("Erase deleted content for good?", "彻底清除已删除的内容？");

    public static string EraseChecking => T("Looking for backups that still hold deleted content…", "正在查找仍保留已删除内容的备份……");

    public static string EraseStepRewrite => T(
        "Rewrite the database file, so no deleted text is left in it.",
        "重写数据库文件，不留下已删除的文字。");

    /// <summary>The second step; it also says when the fresh backup takes the place of the one an earlier erase made.</summary>
    public static string EraseStepBackup(bool replacesEarlier) => replacesEarlier
        ? T(
            "Make one fresh backup of the current data, in place of the backup the last erase made.",
            "为当前数据新做一份备份，替换上次清除时做的那份。")
        : T("Make one fresh backup of the current data.", "为当前数据新做一份备份。");

    /// <summary>The third step, with the list below it; with none to delete, that it deletes none.</summary>
    public static string EraseStepDelete(int copies, long bytes) => copies == 0
        ? T("No backup holds deleted content, so none is deleted.", "没有备份保留已删除的内容，因此不删除任何备份。")
        : T(
            string.Format(Culture, "Delete the {0} below that still hold deleted content ({1}), with the attachment copies beside them:", Plural(copies, "backup", "backups"), FormatSize(bytes)),
            string.Format(CultureInfo.CurrentCulture, "删除下列 {0} 份仍保留已删除内容的备份（共 {1}），连同其中的附件原件：", copies, FormatSize(bytes)));

    public static string EraseNotReached => T(
        "This can’t be undone. It doesn’t reach copies made outside Mindweave, by the system or by you: Time Machine or File History, a synced folder, a file you shared or exported. On a solid-state disk, the old blocks of a deleted file can’t be overwritten on request.",
        "此操作无法撤销。它不涉及 Mindweave 之外由系统或你自己做的副本：时间机器或文件历史记录、同步文件夹、你分享或导出的文件。在固态硬盘上，已删除文件的旧数据块无法按要求覆盖。");

    /// <summary>Running work is stopped first, and only after the user's yes (design §2.6).</summary>
    public static string EraseStopsWork(int answers, int summaries)
    {
        var parts = new List<string>();
        if (answers > 0)
        {
            parts.Add(T(Plural(answers, "answer", "answers"), string.Format(CultureInfo.CurrentCulture, "{0} 个回答", answers)));
        }

        if (summaries > 0)
        {
            parts.Add(T(Plural(summaries, "summary", "summaries"), string.Format(CultureInfo.CurrentCulture, "{0} 个总结", summaries)));
        }

        return T(
            string.Join(" and ", parts) + (answers + summaries == 1 ? " is still running; erasing stops it first." : " are still running; erasing stops them first."),
            "还有 " + string.Join("、", parts) + "在进行，清除前会先停止。");
    }

    public static string EraseConfirm => T("Erase", "彻底清除");

    public static string EraseStopAndConfirm => T("Stop and erase", "停止并清除");

    public static string EraseNotEnoughSpace(long needed, long available) => T(
        string.Format(Culture, "Not enough free space: erasing needs about {0}, and {1} is free. Nothing was changed.", FormatSize(needed), FormatSize(available)),
        string.Format(CultureInfo.CurrentCulture, "可用空间不足：清除约需 {0}，当前可用 {1}。没有做任何改动。", FormatSize(needed), FormatSize(available)));

    public static string EraseRunning => T("Rewriting the database and replacing the backups…", "正在重写数据库并替换备份……");

    public static string EraseDone(int deleted) => deleted == 0
        ? T(
            "Done. The database was rewritten and one fresh backup was made.",
            "已完成：数据库已重写，并新做了一份备份。")
        : T(
            string.Format(Culture, "Done. The database was rewritten, one fresh backup was made, and {0} deleted.", Plural(deleted, "old backup was", "old backups were")),
            string.Format(CultureInfo.CurrentCulture, "已完成：数据库已重写，新做了一份备份，删除了 {0} 份旧备份。", deleted));

    public static string ErasePartly(int left) => T(
        string.Format(Culture, "Done, except for the {0} below, which couldn’t be deleted (in use, or no permission). Erase again to retry.", Plural(left, "backup", "backups")),
        string.Format(CultureInfo.CurrentCulture, "已完成，但下列 {0} 份备份没能删除（可能正被使用，或没有权限）。可以再次清除来重试。", left));

    public static string EraseChanged => T(
        "What will be deleted has changed, and the list is updated. Please confirm again.",
        "要删除的内容有变化，列表已更新，请再确认。");

    public static string EraseRewriteFailed => T(
        "The database couldn’t be rewritten, so nothing was deleted and your data is unchanged. The details are in the log; you can try again.",
        "数据库没能重写，因此没有删除任何内容，数据未改动。详情已记入日志，可以重试。");

    public static string EraseBackupFailed => T(
        "The database was rewritten, but the fresh backup couldn’t be made, so no old backup was deleted. Check the disk space and permissions, then try again.",
        "数据库已重写，但没能新做备份，因此没有删除任何旧备份。请检查磁盘空间与权限后重试。");

    public static string EraseUnreadable => T("Can’t be read", "无法读取");

    public static string EraseUnreadableHint => T(
        "This file can’t be read, so it may hold deleted content; it can’t be restored either.",
        "这个文件无法读取，可能保留着已删除的内容，也无法用来恢复。");

    /// <summary>The badge of the backup an erase made: when it was made, not a state it keeps (owner, 2026-11-30).</summary>
    public static string BackupMadeWhenErasing => T("Made when erasing", "清除时");

    public static string EraseBackupHint => T(
        "Made when deleted content was erased for good. What you delete after that is still in it until the next erase.",
        "彻底清除已删除的内容时做的备份。此后删除的内容仍在其中，直到下一次清除。");

    public static string EraseAgain => T("Erase again", "再次清除");

    /// <summary>Added to a delete confirmation that makes a backup first (requirements §10.8, erasing 5).</summary>
    public static string BackupKeepsDeletedContent => T(
        " It keeps what you delete until you erase it there with “Erase deleted content for good”.",
        "这份备份会保留被删除的内容，可在那里用“彻底清除已删除的内容”清除。");
}
