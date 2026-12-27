using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace DesignDyes;

/// <summary>A color row saved in a design.</summary>
public readonly record struct SavedRow(DyeRow Value, bool Enabled, bool Revert, bool Dawntrail);

/// <summary>
/// Talks to the running Glamourer. Its public IPC (1.7.1.3) can't change a saved design, so this calls the same functions
/// its own Designs tab calls. Every type and function is looked up once when connecting: if a Glamourer update renames
/// one, connecting fails with its name and nothing is ever written.
/// </summary>
public sealed class GlamourerLink
{
    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

    private readonly object designManager, stateManager, fileSystem, ephemeral, previewer, directX;

    private readonly MethodInfo changeValue, changeRevert, changeApply, writeProtected, doApplyEquip, doApplyBonus, doApplyCustomize;
    private readonly MethodInfo dataItem, dataBonus, dataArmor, dataWeapon, dataIds, indexFromKey;
    private readonly MethodInfo getState, changeState, resetState, onHover, readTexture, actorFromPointer, sourceOf;
    private readonly PropertyInfo materials, tab, stateLocked, designName, clipRow, clipMode, clipSet;
    private readonly FieldInfo designData, valueRow, valueEnabled, valueRevert, valueMode, stateModel, stateSources;
    private readonly ConstructorInfo stateValue, objectIndex;
    private readonly Type equipSlot, bonusSlot, customizeIndex, stateIndex, humanSlot, drawObject, rowType, modeType, tableType, dyeRowType, stainType, tableRowType;
    private readonly object manualSettings, gameSettings, manualSource, fixedSource;
    private readonly (FieldInfo Field, FieldInfo Mine)[] rowFields;

    private readonly Stain gud, legacy;

    private sealed record Stain(object File, MethodInfo TryGet, MethodInfo Key, MethodInfo Apply);

    public Assembly Assembly { get; }

    /// <param name="service">Gives Glamourer's own instance of one of its classes.</param>
    /// <param name="gameFile">Reads a file from the game, for the dye templates.</param>
    public GlamourerLink(Assembly glamourer, Func<Type, object> service, Func<string, byte[]?> gameFile)
    {
        Assembly = glamourer;
        Type T(string name) => glamourer.GetType(name) ?? throw new MissingMemberException($"Glamourer has no {name}");

        var managerType = T("Glamourer.Designs.DesignManager");
        var designType = T("Glamourer.Designs.Design");
        var baseType = T("Glamourer.Designs.DesignBase");
        var stateManagerType = T("Glamourer.State.StateManager");
        var actorState = T("Glamourer.State.ActorState");
        var indexType = T("Glamourer.Interop.Material.MaterialValueIndex");
        var savedType = T("Glamourer.Interop.Material.MaterialValueDesign");
        var liveType = T("Glamourer.Interop.Material.MaterialValueState");
        var settings = T("Glamourer.Designs.ApplySettings");
        var previewType = T("Glamourer.Interop.Material.LiveColorTablePreviewer");
        var directType = T("Glamourer.Interop.Material.DirectXService");
        var clipboard = T("Glamourer.Gui.Materials.ColorRowClipboard");
        var fileSystemType = T("Glamourer.Designs.DesignFileSystem");
        var ephemeralType = T("Glamourer.Config.EphemeralConfig");
        rowType = T("Glamourer.Interop.Material.ColorRow");
        modeType = rowType.GetNestedType("Mode", Any) ?? throw new MissingMemberException("ColorRow.Mode");

        changeValue = Method(managerType, "ChangeMaterialValue", 4);
        changeRevert = Method(managerType, "ChangeMaterialRevert", 3);
        changeApply = Method(managerType, "ChangeApplyMaterialValue", 3);
        writeProtected = Method(designType, "WriteProtected", 0);
        doApplyEquip = Method(designType, "DoApplyEquip", 1);
        doApplyBonus = Method(designType, "DoApplyBonusItem", 1);
        doApplyCustomize = Method(designType, "DoApplyCustomize", 1);
        customizeIndex = doApplyCustomize.GetParameters()[0].ParameterType;
        designName = Prop(designType, "Name");
        materials = Prop(designType, "Materials");
        designData = Field(baseType, "_designData");
        tab = Prop(ephemeralType, "SelectedMainTab");
        indexFromKey = indexType.GetMethods(Any).Single(m => m.Name == "FromKey" && m.GetParameters().Length == 1);

        var data = designData.FieldType;
        dataItem = Method(data, "Item", 1);
        dataBonus = Method(data, "BonusItem", 1);
        dataArmor = Method(data, "Armor", 1);
        dataWeapon = Method(data, "Weapon", 1);
        dataIds = Method(data, "GetIds", 2);
        equipSlot = dataArmor.GetParameters()[0].ParameterType;
        bonusSlot = dataBonus.GetParameters()[0].ParameterType;
        drawObject = dataIds.GetParameters()[0].ParameterType;
        humanSlot = dataIds.GetParameters()[1].ParameterType;

        valueRow = Field(savedType, "Value");
        valueEnabled = Field(savedType, "Enabled");
        valueRevert = Field(savedType, "Revert");
        valueMode = Field(savedType, "Mode");
        rowFields = typeof(DyeRow).GetFields(BindingFlags.Public | BindingFlags.Instance)
            .Select(f => (Field(rowType, f.Name), f)).ToArray();
        foreach (var (theirs, mine) in rowFields)
            if (theirs.FieldType != mine.FieldType)
                throw new MissingMemberException($"ColorRow.{mine.Name} changed its type");

        getState = stateManagerType.GetMethods(Any).Single(m => m.Name == "GetOrCreate" && m.GetParameters().Length == 2);
        changeState = Method(stateManagerType, "ChangeMaterialValue", 4);
        resetState = Method(stateManagerType, "ResetMaterialValue", 3);
        stateModel = Field(actorState, "ModelData");
        stateLocked = Prop(actorState, "IsLocked");
        stateValue = liveType.GetConstructors(Any).Single(c =>
            c.GetParameters().Length == 4 && c.GetParameters()[2].ParameterType == dataIds.ReturnType);
        manualSource = Enum.Parse(stateValue.GetParameters()[3].ParameterType, "Manual");
        fixedSource = Enum.Parse(manualSource.GetType(), "Fixed");
        stateSources = Field(actorState, "Sources");
        stateIndex = T("Glamourer.State.StateIndex");
        sourceOf = stateSources.FieldType.GetProperty("Item", Any, null, manualSource.GetType(), new[] { stateIndex }, null)?.GetMethod
                   ?? throw new MissingMemberException("StateSources[StateIndex]");
        foreach (var slot in DyeSlot.All) SourceIndex(slot);
        manualSettings = Field(settings, "Manual").GetValue(null)!;
        gameSettings = Field(settings, "Game").GetValue(null)!;
        var actor = getState.GetParameters()[0].ParameterType;
        actorFromPointer = actor.GetMethods(Any).Single(m =>
            m.Name == "op_Implicit" && m.ReturnType == actor && m.GetParameters()[0].ParameterType == typeof(nint?));

        onHover = Method(previewType, "OnHover", 3);
        objectIndex = onHover.GetParameters()[1].ParameterType.GetConstructor(new[] { typeof(ushort) })
                      ?? throw new MissingMemberException("ObjectIndex(ushort)");
        tableType = onHover.GetParameters()[2].ParameterType.GetElementType()!;
        readTexture = Method(directType, "TryGetColorTable", 2);
        if (SizeOf(tableType) != DyeRow.TableBytes) throw new MissingMemberException("ColorTable changed its size");

        clipRow = Prop(clipboard, "Row");
        clipMode = Prop(clipboard, "RowMode");
        clipSet = Prop(clipboard, "IsSet");

        // Dye templates, to show the normal dyes of gear that isn't being worn.
        var gameData = tableType.Assembly;
        Type G(string name) => gameData.GetType(name) ?? throw new MissingMemberException($"Penumbra.GameData has no {name}");
        var files = tableType.DeclaringType!.Namespace!;
        dyeRowType = G(files + ".ColorDyeTableRow");
        tableRowType = G(files + ".ColorTableRow");
        var stm = G("Penumbra.GameData.Files.StmFile`1");
        Stain Load(string pack)
        {
            var packType = G("Penumbra.GameData.Files.StainMapStructs." + pack);
            var file = stm.MakeGenericType(packType);
            var path = (string)Field(packType, "DefaultStmPath").GetValue(null)!;
            var bytes = gameFile(path) ?? throw new InvalidOperationException($"{path} could not be read");
            var tryGet = Method(file, "TryGetValue", 3);
            var key = tryGet.GetParameters()[0].ParameterType;
            return new Stain(
                file.GetConstructor(new[] { typeof(byte[]) })!.Invoke(new object[] { bytes }), tryGet,
                key.GetMethods(Any).Single(m => m.Name == "op_Implicit" && m.GetParameters()[0].ParameterType == typeof(ushort)),
                tableRowType.GetMethod("ApplyDye", Any, new[] { dyeRowType, packType }) ?? throw new MissingMemberException("ColorTableRow.ApplyDye"));
        }
        gud = Load("DyePack");
        legacy = Load("LegacyDyePack");
        stainType = gud.TryGet.GetParameters()[1].ParameterType;
        if (SizeOf(stainType) != 1 || SizeOf(dyeRowType) != 4 || SizeOf(tableRowType) != DyeRow.HalvesPerRow * 2)
            throw new MissingMemberException("The dye types changed their size");

        designManager = service(managerType);
        stateManager = service(stateManagerType);
        fileSystem = service(fileSystemType);
        ephemeral = service(ephemeralType);
        previewer = service(previewType);
        directX = service(directType);
    }

    // ---- the Designs tab

    public bool DesignsTabOpen => tab.GetValue(ephemeral)?.ToString() == "Designs";

    /// <summary>The one design that is selected in Glamourer, or null.</summary>
    public object? SelectedDesign()
    {
        var selection = Get(fileSystem, "Selection");
        if (selection == null) return null;
        if (Get(selection, "OrderedNodes") is ICollection { Count: > 1 }) return null;
        var node = Get(selection, "Selection");
        if (node is IEnumerable) node = Get(selection, "SingleSelection");
        if (node == null) return null;
        var value = Get(node, "Value");
        return value != null && materials.DeclaringType!.IsInstanceOfType(value) ? value : null;
    }

    public bool Locked(object design) => (bool)writeProtected.Invoke(design, null)!;

    public string NameOf(object design) => designName.GetValue(design) as string ?? string.Empty;

    /// <summary>The design itself changes what is in this slot: its checkbox in Glamourer is on.</summary>
    public bool Sets(object design, DyeSlot slot) => (bool)(
        slot.IsBody ? doApplyCustomize.Invoke(design, new[] { Enum.Parse(customizeIndex, slot.Customize) })
        : slot.IsGlasses ? doApplyBonus.Invoke(design, new[] { Enum.Parse(bonusSlot, slot.EquipSlot) })
        : doApplyEquip.Invoke(design, new[] { Enum.Parse(equipSlot, slot.EquipSlot) }))!;

    public Gear GearOf(object design, DyeSlot slot)
    {
        if (slot.IsBody) return new Gear(false, string.Empty, 0, 0, 0, 0, 0);
        var data = designData.GetValue(design)!;
        if (slot.IsGlasses)
        {
            var bonus = Enum.Parse(bonusSlot, slot.EquipSlot);
            var item = dataBonus.Invoke(data, new[] { bonus })!;
            var ids = dataIds.Invoke(data, new[] { Enum.ToObject(drawObject, slot.DrawObject), Enum.Parse(humanSlot, "Glasses") })!;
            var g = BitConverter.ToUInt64(ToBytes(ids));
            return new Gear((bool)doApplyBonus.Invoke(design, new[] { bonus })!, ItemName(item), (ushort)g, 0, (byte)(g >> 32), 0, 0);
        }

        var equip = Enum.Parse(equipSlot, slot.EquipSlot);
        var name = ItemName(dataItem.Invoke(data, new[] { equip })!);
        var applied = (bool)doApplyEquip.Invoke(design, new[] { equip })!;
        var weapon = (slot.IsWeapon ? dataWeapon : dataArmor).Invoke(data, new[] { equip })!;
        var v = BitConverter.ToUInt64(ToBytes(weapon));
        // CharacterWeapon: set, type, variant, -, stains. CharacterArmor: set, variant, stains.
        return slot.IsWeapon
            ? new Gear(applied, name, (ushort)v, (ushort)(v >> 16), (byte)(v >> 32), (byte)(v >> 48), (byte)(v >> 56))
            : new Gear(applied, name, (ushort)v, 0, (byte)(v >> 16), (byte)(v >> 24), (byte)(v >> 32));
    }

    private static string ItemName(object item) => Get(item, "Name")?.ToString() ?? string.Empty;

    /// <summary>Every color row the design has saved, by Glamourer's own key.</summary>
    public Dictionary<uint, SavedRow> RowsOf(object design)
    {
        var rows = new Dictionary<uint, SavedRow>();
        foreach (var entry in (IEnumerable)materials.GetValue(design)!)
        {
            var pair = (ITuple)entry;
            var saved = pair[1]!;
            rows[(uint)pair[0]!] = new SavedRow(FromTheirs(valueRow.GetValue(saved)!), (bool)valueEnabled.GetValue(saved)!,
                (bool)valueRevert.GetValue(saved)!, IsDawntrail(valueMode.GetValue(saved)!));
        }
        return rows;
    }

    /// <summary>Saves a row in the design, switched on. Glamourer writes the file and keeps it in its own undo history.</summary>
    /// <param name="wasRevert">The saved row was one that puts the gear's own colors back.</param>
    public void SetRow(object design, uint key, in DyeRow row, bool dawntrail, bool wasRevert)
    {
        if (Locked(design)) return;
        var index = Index(key);
        changeValue.Invoke(designManager, new[] { design, index, ToTheirs(row), Mode(dawntrail) });
        // Every call lands in Glamourer's undo history, also when nothing changes, so only when it's needed.
        if (wasRevert) changeRevert.Invoke(designManager, new[] { design, index, false });
        changeApply.Invoke(designManager, new[] { design, index, true });
    }

    public void RemoveRow(object design, uint key)
    {
        if (Locked(design)) return;
        changeValue.Invoke(designManager, new[] { design, Index(key), null, null });
    }

    // ---- the character

    /// <summary>
    /// Shows a row on the character, or with no row, goes back to what the game has there. When automation put the piece
    /// on, the color counts as automation's too: as a change by hand it would win over every design from then on.
    /// </summary>
    public void Show(nint character, DyeSlot slot, uint key, in DyeRow game, DyeRow? shown)
    {
        var actor = actorFromPointer.Invoke(null, new object[] { character });
        var args = new[] { actor, null };
        if (!(bool)getState.Invoke(stateManager, args)! || args[1] is not { } state || (bool)stateLocked.GetValue(state)!) return;

        if (shown is not { } row)
        {
            resetState.Invoke(stateManager, new[] { state, Index(key), gameSettings });
            return;
        }
        var model = dataIds.Invoke(stateModel.GetValue(state)!,
            new[] { Enum.ToObject(drawObject, slot.DrawObject), Enum.ToObject(humanSlot, slot.Index) })!;
        var source = sourceOf.Invoke(stateSources.GetValue(state), new[] { SourceIndex(slot) })!.Equals(fixedSource) ? fixedSource : manualSource;
        var value = stateValue.Invoke(new[] { ToTheirs(game), ToTheirs(row), model, source });
        changeState.Invoke(stateManager, new[] { state, Index(key), value, manualSettings });
    }

    /// <summary>Makes a row blink on the character for this frame. Row 255 is all of them.</summary>
    public unsafe void Highlight(uint key, ushort actorIndex, FFXIVClientStructs.FFXIV.Client.Graphics.Kernel.Texture* texture)
    {
        if (texture == null) return;
        var args = new object?[] { Pointer.Box(texture, typeof(FFXIVClientStructs.FFXIV.Client.Graphics.Kernel.Texture*)), null };
        if (!(bool)readTexture.Invoke(directX, args)!) return;
        onHover.Invoke(previewer, new[] { Index(key), objectIndex.Invoke(new object[] { actorIndex }), args[1] });
    }

    // ---- copy and paste, shared with Glamourer's own window

    public (DyeRow Row, bool Dawntrail)? Clipboard
    {
        get => (bool)clipSet.GetValue(null)! ? (FromTheirs(clipRow.GetValue(null)!), IsDawntrail(clipMode.GetValue(null)!)) : null;
        set
        {
            if (value is not { } v) return;
            clipRow.SetValue(null, ToTheirs(v.Row));
            clipMode.SetValue(null, Mode(v.Dawntrail));
        }
    }

    // ---- normal dyes on a color table that came from a file

    /// <param name="dyes">The material's dye table, 4 bytes a row.</param>
    public void ApplyDyes(Span<Half> table, ReadOnlySpan<byte> dyes, bool dawntrail, byte stain1, byte stain2)
    {
        if (stain1 == 0 && stain2 == 0 || dyes.Length < DyeRow.Rows * 4) return;
        var templates = dawntrail ? gud : legacy;
        for (var i = 0; i < DyeRow.Rows; i++)
        {
            var bits = BitConverter.ToUInt32(dyes.Slice(i * 4, 4));
            var channel = bits >> 27 & 3;
            var stain = channel == 0 ? stain1 : channel == 1 ? stain2 : (byte)0;
            if (stain == 0) continue;

            var args = new[] { templates.Key.Invoke(null, new object[] { (ushort)(bits >> 16 & 0x7FF) }), FromBytes(stainType, new[] { stain }), null };
            if (!(bool)templates.TryGet.Invoke(templates.File, args)!) continue;

            var cells = MemoryMarshal.AsBytes(table.Slice(i * DyeRow.HalvesPerRow, DyeRow.HalvesPerRow));
            var row = FromBytes(tableRowType, cells.ToArray());
            templates.Apply.Invoke(row, new[] { FromBytes(dyeRowType, dyes.Slice(i * 4, 4).ToArray()), args[2] });
            ToBytes(row).CopyTo(cells);
        }
    }

    // ---- helpers

    /// <summary>Where Glamourer keeps who changed the thing in this slot.</summary>
    private object SourceIndex(DyeSlot slot)
    {
        var (type, name) = slot.IsBody ? (customizeIndex, slot.Customize) : slot.IsGlasses ? (bonusSlot, slot.EquipSlot) : (equipSlot, slot.EquipSlot);
        foreach (var owner in new[] { stateIndex, Assembly.GetType("Glamourer.State.StateExtensions") })
            foreach (var m in owner?.GetMethods(Any) ?? Array.Empty<MethodInfo>())
                if (m.IsStatic && m.Name is "op_Implicit" or "ToState" && m.ReturnType == stateIndex && m.GetParameters() is { Length: > 0 } p && p[0].ParameterType == type)
                    return m.Invoke(null, p.Length == 1 ? new[] { Enum.Parse(type, name) } : new[] { Enum.Parse(type, name), false })!;
        throw new MissingMemberException($"StateIndex for {slot.Label}");
    }

    private object Index(uint key) => indexFromKey.Invoke(null, new object[] { key })!;
    private object Mode(bool dawntrail) => Enum.Parse(modeType, dawntrail ? "Dawntrail" : "Legacy");
    private static bool IsDawntrail(object mode) => mode.ToString() == "Dawntrail";

    private object ToTheirs(in DyeRow row)
    {
        object mine = row, theirs = Activator.CreateInstance(rowType)!;
        foreach (var (f, m) in rowFields) f.SetValue(theirs, m.GetValue(mine));
        return theirs;
    }

    private DyeRow FromTheirs(object theirs)
    {
        object mine = new DyeRow();
        foreach (var (f, m) in rowFields) m.SetValue(mine, f.GetValue(theirs));
        return (DyeRow)mine;
    }

    /// <summary>A property or field by name, also one that is only there through an interface.</summary>
    private static object? Get(object o, string name)
    {
        for (var t = o.GetType(); t != null; t = t.BaseType)
        {
            const BindingFlags own = Any | BindingFlags.DeclaredOnly;
            if (t.GetProperty(name, own) is { } p && p.GetIndexParameters().Length == 0) return p.GetValue(o);
            if (t.GetField(name, own) is { } f) return f.GetValue(o);
        }
        foreach (var i in o.GetType().GetInterfaces())
            if (i.GetProperty(name) is { } p) return p.GetValue(o);
        return null;
    }

    private static MethodInfo Method(Type type, string name, int parameters)
    {
        for (var t = type; t != null; t = t.BaseType)
        {
            var found = t.GetMethods(Any | BindingFlags.DeclaredOnly)
                .Where(m => m.Name == name && m.GetParameters().Length == parameters).ToList();
            if (found.Count == 1) return found[0];
            if (found.Count > 1) throw new AmbiguousMatchException($"{type.Name}.{name}");
        }
        throw new MissingMethodException(type.Name, name);
    }

    private static PropertyInfo Prop(Type type, string name)
    {
        for (var t = type; t != null; t = t.BaseType)
            if (t.GetProperty(name, Any | BindingFlags.DeclaredOnly) is { } p) return p;
        throw new MissingMemberException(type.Name, name);
    }

    private static FieldInfo Field(Type type, string name) =>
        type.GetField(name, Any) ?? throw new MissingFieldException(type.Name, name);

    private static readonly MethodInfo ToBytesOf = typeof(GlamourerLink).GetMethod(nameof(ToBytesT), Any)!;
    private static readonly MethodInfo FromBytesOf = typeof(GlamourerLink).GetMethod(nameof(FromBytesT), Any)!;
    private static readonly MethodInfo SizeOfT = typeof(Unsafe).GetMethod(nameof(Unsafe.SizeOf))!;

    private static byte[] ToBytes(object value) =>
        (byte[])ToBytesOf.MakeGenericMethod(value.GetType()).Invoke(null, new[] { value })!;

    private static object FromBytes(Type type, byte[] bytes) =>
        FromBytesOf.MakeGenericMethod(type).Invoke(null, new object[] { bytes })!;

    private static int SizeOf(Type type) => (int)SizeOfT.MakeGenericMethod(type).Invoke(null, null)!;

    private static byte[] ToBytesT<T>(T value) where T : struct
    {
        var bytes = new byte[Unsafe.SizeOf<T>()];
        Unsafe.WriteUnaligned(ref bytes[0], value);
        return bytes;
    }

    private static object FromBytesT<T>(byte[] bytes) where T : struct => Unsafe.ReadUnaligned<T>(ref bytes[0]);
}
