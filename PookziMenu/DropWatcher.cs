using System;
using System.Runtime.InteropServices;
using Dalamud.Bindings.ImGui;
using Dalamud.Utility;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;
using FFXIVClientStructs.FFXIV.Component.GUI;
using SlotType = FFXIVClientStructs.FFXIV.Client.UI.Misc.RaptureHotbarModule.HotbarSlotType;

namespace PookziMenu;

/// <summary>Notices when something is dragged from the game's windows or hotbars and dropped on the menu.</summary>
internal sealed unsafe class DropWatcher(Menu menu)
{
    private Entry? candidate;
    private bool tried, mouseWasDown;
    private int target = -1;
    private int targetFrame;
    private ulong lastItem;
    private long droppedAt = long.MinValue / 2;
    private string notice = "";

    public bool Dragging { get; private set; }
    public bool JustDropped => Dragging || Environment.TickCount64 - droppedAt < 250;
    public string Notice => Environment.TickCount64 - droppedAt < 3000 ? notice : "";

    public void Over(Group group)
    {
        target = (int)group;
        targetFrame = ImGui.GetFrameCount();
    }

    public void Update()
    {
        var stage = AtkStage.Instance();
        Dragging = stage != null && stage->DragDropManager.IsDragging;
        try { FollowDrag(Dragging ? &stage->DragDropManager : null); }
        catch (Exception ex)
        {
            candidate = null;
            Svc.Log.Error(ex, "Dropping something on the menu failed");
        }
    }

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);

    private void FollowDrag(AtkDragDropManager* drag)
    {
        var down = (GetAsyncKeyState(1) & 0x8000) != 0;
        var released = mouseWasDown && !down;
        mouseWasDown = down;
        var over = target >= 0 && ImGui.GetFrameCount() - targetFrame <= 2 ? target : -1;

        if (drag == null)
        {
            if (Svc.GameGui.HoveredItem != 0) lastItem = Svc.GameGui.HoveredItem;
            // The game was quicker to see the button go up.
            if (candidate is { } late && over >= 0 && released) Add(late, (Group)over);
            candidate = null;
            tried = false;
            target = -1;
            return;
        }
        if (over < 0) return;
        // Read it before the drag ends; it doesn't change on the way.
        if (!tried)
        {
            tried = true;
            candidate = Identify(drag);
        }
        if (!released) return;
        // End the drag ourselves, or the game would see an item thrown on the ground and ask to discard it.
        drag->CancelDragDrop(false, true);
        if (candidate is { } found) Add(found, (Group)over);
        else
        {
            droppedAt = Environment.TickCount64;
            notice = "That can't go in the menu";
        }
        candidate = null;
        target = -1;
    }

    /// <summary>What is being dragged, as the type and id a hotbar slot would get. Null if a hotbar wouldn't take it.</summary>
    private Entry? Identify(AtkDragDropManager* drag)
    {
        var source = drag->DragDrop1 != null ? drag->DragDrop1 : drag->DragDrop2;
        var payload = source == null ? null : source->GetPayloadContainer();
        if (payload == null) return null;
        var kind = source->DragDropType;
        var type = UIGlobals.GetHotbarSlotTypeFromDragDropType(kind);
        var (a, b, index) = (payload->Int1, payload->Int2, source->DragDropReferenceIndex);
        var shown = drag->DragDropS == null ? 0 : drag->DragDropS->GetIconId();
        var icon = shown > 0 ? (uint)shown % 1_000_000 : 0;

        bool Same(Entry? d) => d is { } x && (icon == 0 || x.Icon % 1_000_000 == icon);
        Entry? found = null;
        switch (type)
        {
            case SlotType.Empty:
                break;
            case SlotType.InventoryItem:
                if (a is >= 48 and <= 51 && Sorted(index) is { } place) found = Menu.Resolve(type, place);
                if (!Same(found)) found = null;
                break;
            case SlotType.KeyItem or SlotType.Crystal:
                if (index >= 0) found = Menu.Resolve(type, (uint)index);
                if (!Same(found)) found = null;
                break;
            default:
                if (b > 0 || type is SlotType.GearSet or SlotType.Macro) found = Menu.Resolve(type, (uint)b);
                // A macro can show any icon; the others must look like what is under the mouse.
                if (type != SlotType.Macro && !Same(found)) found = null;
                break;
        }
        // From a hotbar: look at the slot itself.
        if (found == null && kind is >= DragDropType.ActionBar_Macro and <= DragDropType.ActionBar_QuickPanel) found = OnHotbar(a, b, icon);
        // An item's id is also known from the tooltip that was open when the drag began.
        if (found == null && lastItem is > 0 and < uint.MaxValue && (type is SlotType.InventoryItem or SlotType.Item or SlotType.KeyItem or SlotType.Crystal or SlotType.EventItem))
        {
            found = Menu.Resolve(lastItem is >= 2_000_000 ? SlotType.EventItem : SlotType.Item, (uint)lastItem);
            if (icon == 0 || !Same(found)) found = null;
        }
        return found;
    }

    /// <summary>The hotbar slot at that place if it has that icon, or else the first one that does.</summary>
    private static Entry? OnHotbar(int bar, int slot, uint icon)
    {
        var module = RaptureHotbarModule.Instance();
        if (module == null || !module->ModuleReady || icon == 0) return null;
        Entry? At(uint b, uint i)
        {
            var s = module->GetSlotById(b, i);
            if (s == null || s->IsEmpty || s->CommandType == SlotType.Empty || s->IconId % 1_000_000 != icon) return null;
            return new Entry(s->CommandType, s->CommandId, s->IconId, s->PopUpHelp.AsDalamudSeString().TextValue, "");
        }
        if (bar is >= 0 and < 10 && slot is >= 0 and < 12 && At((uint)bar, (uint)slot) is { } there) return there;
        for (var b = 0u; b < 10; b++)
            for (var i = 0u; i < 12; i++)
                if (At(b, i) is { } found) return found;
        return null;
    }

    /// <summary>Page and slot of an item in the bags, from its place in the sorted view.</summary>
    private static uint? Sorted(int index)
    {
        var order = ItemOrderModule.Instance();
        var sorter = order == null ? null : order->InventorySorter;
        if (sorter == null || index < 0 || index >= sorter->Items.LongCount) return null;
        var item = sorter->Items[index].Value;
        return item == null ? null : (uint)item->Page << 16 | item->Slot;
    }

    private void Add(Entry found, Group group)
    {
        droppedAt = Environment.TickCount64;
        notice = "";
        menu.Add(group, found.Type, found.Id);
        menu.Show(group);
    }
}
