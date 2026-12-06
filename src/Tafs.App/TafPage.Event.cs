using Tafs.Core.Taf;

namespace Tafs.App;

/// <summary>
/// Approve on an app event in Setup (P4): its filters first, in the sheet Coach's app-event card opens too
/// (<see cref="EventApprovalDialog"/>); then Setup drawn again from the dial as tafs cloud now has it.
/// </summary>
public sealed partial class TafPage
{
    async Task ApproveEventAsync(KnobItem item, int version, Func<int, KnobItem, Task<KnobEventResult>> approve)
    {
        if (item.Approval is null) return;
        var outcome = await EventApprovalDialog.ShowAsync(XamlRoot, ActualTheme, item, version, approve);
        if (outcome.Knob is { } read) knob = read;
        ShowSetup();
        await LoadKnobAsync();
    }
}
