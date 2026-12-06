using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using System.Runtime.Versioning;
using Mindweave.Core.Conversations;

namespace Mindweave.Infrastructure.Platform;

/// <summary>How far a reading of the selection through UI Automation got.</summary>
internal enum SelectionStep
{
    /// <summary>Text came back.</summary>
    Read,

    /// <summary>No element has the keyboard focus.</summary>
    NoFocus,

    /// <summary>Neither the focused element nor the elements around it give text (no text pattern).</summary>
    NoTextPattern,

    /// <summary>The element gives text, but nothing is selected in it (or only spaces).</summary>
    Empty,

    /// <summary>UI Automation failed or the application did not answer in time.</summary>
    Failed,
}

/// <summary>What a reading got: how far it came, the text, and the process of the focused element (0 when none).</summary>
internal readonly record struct TextSelection(SelectionStep Step, string? Text, int FocusedProcess = 0);

/// <summary>Reads the text selected in the focused element of another application; synchronous, on the caller's thread.</summary>
internal interface ISelectedText
{
    TextSelection Read();
}

/// <summary>
/// The selection through UI Automation's text pattern (requirements §10.11.1 on Windows): the focused element, or the nearest
/// element above it that gives text (a browser's page when a link has the focus), and its selection's ranges, joined by line
/// breaks. Edge, Chrome, Word, Notepad and WPF applications answer; many older Win32 applications and some Electron ones do
/// not. Called through source-generated COM, so it works from the cross-platform build. Must run on a thread of the
/// multithreaded apartment, never on the UI thread: UI Automation may call back into the application that asks.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed partial class WindowsUiAutomationText : ISelectedText
{
    /// <summary>How many elements above the focused one are asked for text.</summary>
    internal const int Ancestors = 6;

    private static readonly StrategyBasedComWrappers Wrappers = new();

    public TextSelection Read()
    {
        var automation = Create();
        var walker = default(IUIAutomationTreeWalker);
        var held = new HashSet<object>(ReferenceEqualityComparer.Instance);
        try
        {
            var focused = automation.GetFocusedElement();
            if (focused is null)
            {
                return new(SelectionStep.NoFocus, null);
            }

            held.Add(focused);
            var process = focused.GetCurrentProcessId();
            var element = focused;
            IUIAutomationTextPattern? pattern = null;
            for (var depth = 0; depth <= Ancestors && element is not null; depth++)
            {
                pattern = PatternOf(element);
                if (pattern is not null)
                {
                    held.Add(pattern);
                    break;
                }

                walker ??= automation.GetControlViewWalker();
                element = walker.GetParentElement(element);
                if (element is not null)
                {
                    held.Add(element);
                }
            }

            if (pattern is null)
            {
                return new(SelectionStep.NoTextPattern, null, process);
            }

            var ranges = pattern.GetSelection();
            if (ranges is null)
            {
                return new(SelectionStep.Empty, null, process);
            }

            held.Add(ranges);
            var parts = new List<string>();
            var count = ranges.GetLength();
            for (var i = 0; i < count; i++)
            {
                var range = ranges.GetElement(i);
                if (range is null)
                {
                    continue;
                }

                held.Add(range);
                var text = range.GetText(QuoteBlock.MaxText + 1);
                if (!string.IsNullOrWhiteSpace(text))
                {
                    parts.Add(text);
                }
            }

            return parts.Count == 0 ? new(SelectionStep.Empty, null, process) : new(SelectionStep.Read, string.Join('\n', parts), process);
        }
        finally
        {
            // The automation object and the pattern were wrapped as unique instances, so they are released now, on this thread.
            // The rest came through the generated marshallers, which share wrappers: FinalRelease leaves those to the finalizer.
            // UI Automation's client objects are free-threaded, so the later release does no harm.
            held.Add(automation);
            if (walker is not null)
            {
                held.Add(walker);
            }

            foreach (var item in held)
            {
                (item as ComObject)?.FinalRelease();
            }
        }
    }

    private static unsafe IUIAutomationTextPattern? PatternOf(IUIAutomationElement element)
    {
        var iid = UiAutomationIds.TextPattern;
        var pointer = element.GetCurrentPatternAs(UiAutomationIds.TextPatternId, &iid);
        if (pointer == 0)
        {
            return null;
        }

        try
        {
            return (IUIAutomationTextPattern)Wrappers.GetOrCreateObjectForComInstance(pointer, CreateObjectFlags.UniqueInstance);
        }
        finally
        {
            _ = Marshal.Release(pointer);
        }
    }

    private static IUIAutomation Create()
    {
        var clsid = UiAutomationIds.CUIAutomation;
        var iid = UiAutomationIds.Automation;
        var result = CoCreateInstance(clsid, 0, ClsctxInprocServer, iid, out var pointer);
        Marshal.ThrowExceptionForHR(result);
        try
        {
            return (IUIAutomation)Wrappers.GetOrCreateObjectForComInstance(pointer, CreateObjectFlags.UniqueInstance);
        }
        finally
        {
            _ = Marshal.Release(pointer);
        }
    }

    private const uint ClsctxInprocServer = 0x1;

    [LibraryImport("ole32.dll")]
    private static partial int CoCreateInstance(in Guid clsid, nint outer, uint context, in Guid iid, out nint instance);
}

/// <summary>
/// The identifiers of UI Automation's client interfaces, as UIAutomationClient.h has them; checked against the interop
/// assembly Microsoft publishes (Interop.UIAutomationClient 10.19041.0) on 2026-12-06.
/// </summary>
internal static class UiAutomationIds
{
    public const string AutomationIid = "30CBE57D-D9D0-452A-AB13-7AC5AC4825EE";
    public const string ElementIid = "D22108AA-8AC5-49A5-837B-37BBB3D7591E";
    public const string TreeWalkerIid = "4042C624-389C-4AFC-A630-9DF854A541FC";
    public const string TextPatternIid = "32EBA289-3583-42C9-9C59-3B6D9A1E9B6A";
    public const string TextRangeArrayIid = "CE4AE76A-E717-4C98-81EA-47371D028EB6";
    public const string TextRangeIid = "A543CC6A-F4AE-494B-8239-C814481187A8";

    /// <summary>UIA_TextPatternId.</summary>
    public const int TextPatternId = 10014;

    public static readonly Guid CUIAutomation = new("FF48DBA4-60EF-4201-AA87-54103EEF594E");
    public static readonly Guid Automation = new(AutomationIid);
    public static readonly Guid TextPattern = new(TextPatternIid);
}

// The interfaces declare their methods in the order of the vtable, up to the last one used. A method whose name starts with
// "Unused" holds a slot only and is never called. UiAutomationLayoutTests pins each used method's slot.

[GeneratedComInterface]
[Guid(UiAutomationIds.AutomationIid)]
internal partial interface IUIAutomation
{
    void UnusedCompareElements();

    void UnusedCompareRuntimeIds();

    void UnusedGetRootElement();

    void UnusedElementFromHandle();

    void UnusedElementFromPoint();

    IUIAutomationElement? GetFocusedElement();

    void UnusedGetRootElementBuildCache();

    void UnusedElementFromHandleBuildCache();

    void UnusedElementFromPointBuildCache();

    void UnusedGetFocusedElementBuildCache();

    void UnusedCreateTreeWalker();

    IUIAutomationTreeWalker GetControlViewWalker();
}

[GeneratedComInterface]
[Guid(UiAutomationIds.ElementIid)]
internal unsafe partial interface IUIAutomationElement
{
    void UnusedSetFocus();

    void UnusedGetRuntimeId();

    void UnusedFindFirst();

    void UnusedFindAll();

    void UnusedFindFirstBuildCache();

    void UnusedFindAllBuildCache();

    void UnusedBuildUpdatedCache();

    void UnusedGetCurrentPropertyValue();

    void UnusedGetCurrentPropertyValueEx();

    void UnusedGetCachedPropertyValue();

    void UnusedGetCachedPropertyValueEx();

    /// <summary>The pattern as the interface <paramref name="iid"/> points to; 0 when the element does not support it.</summary>
    nint GetCurrentPatternAs(int patternId, Guid* iid);

    void UnusedGetCachedPatternAs();

    void UnusedGetCurrentPattern();

    void UnusedGetCachedPattern();

    void UnusedGetCachedParent();

    void UnusedGetCachedChildren();

    int GetCurrentProcessId();
}

[GeneratedComInterface]
[Guid(UiAutomationIds.TreeWalkerIid)]
internal partial interface IUIAutomationTreeWalker
{
    IUIAutomationElement? GetParentElement(IUIAutomationElement element);
}

[GeneratedComInterface]
[Guid(UiAutomationIds.TextPatternIid)]
internal partial interface IUIAutomationTextPattern
{
    void UnusedRangeFromPoint();

    void UnusedRangeFromChild();

    IUIAutomationTextRangeArray? GetSelection();
}

[GeneratedComInterface]
[Guid(UiAutomationIds.TextRangeArrayIid)]
internal partial interface IUIAutomationTextRangeArray
{
    int GetLength();

    IUIAutomationTextRange? GetElement(int index);
}

[GeneratedComInterface]
[Guid(UiAutomationIds.TextRangeIid)]
internal partial interface IUIAutomationTextRange
{
    void UnusedClone();

    void UnusedCompare();

    void UnusedCompareEndpoints();

    void UnusedExpandToEnclosingUnit();

    void UnusedFindAttribute();

    void UnusedFindText();

    void UnusedGetAttributeValue();

    void UnusedGetBoundingRectangles();

    void UnusedGetEnclosingElement();

    [return: MarshalAs(UnmanagedType.BStr)]
    string? GetText(int maxLength);
}
