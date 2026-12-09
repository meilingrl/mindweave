# Fixes after the compute day: what was done

One row per unit of [plan.md](plan.md), added with the unit's commit. "This commit" is the commit that adds the row (`git log --grep '^U<nn>'`).

| Unit | Findings | Choice | What changed | Test | Commit |
| --- | --- | --- | --- | --- | --- |
| U01 | P1-1 | Recommended, not yet answered: question 12 (a) | The erase dialog shows a line in the warning colour under each listed "Before restore" backup and each replaced database: "Not only deleted content: this may be the only copy of what was written before that restore." (不只是已删除的内容：这可能是那次恢复前所写内容唯一的副本。) A copy that cannot be read gets no such line, since nothing can restore it. What erasing removes is unchanged. Look: `EraseGalleryTests` redraws it (erase-3, light and dark, English and Chinese) into `MINDWEAVE_SCREENSHOT_DIR`. | New, `tests/Mindweave.Desktop.Tests/EraseUiTests.cs` `After_a_restore_the_copies_of_the_data_from_before_it_are_marked_as_maybe_the_only_copy`: ask, back up, ask again, restore from the storage page, add a replaced database (a copy under a replaced name: artificial setup), open the erase dialog; both copies show the line. Red before the fix (0 lines shown of 2). One line added to `A_deleted_conversation_with_branches_…`: a "Before deleting a conversation" backup shows no line. | This commit |
