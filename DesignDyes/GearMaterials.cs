using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Dalamud.Plugin.Ipc;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.Graphics.Kernel;
using FFXIVClientStructs.FFXIV.Client.Graphics.Scene;
using FFXIVClientStructs.FFXIV.Client.System.Resource.Handle;

namespace DesignDyes;

/// <summary>One material of a piece of gear, with its colors before any advanced dye.</summary>
public sealed record GearMaterial(int Index, string Path, bool Dawntrail, Half[] Table);

/// <summary>
/// Finds the color tables of a piece of gear: from the character while it's worn, otherwise from its files, with the mods
/// that are switched on for the character in Penumbra.
/// </summary>
public static unsafe class GearMaterials
{
    public const int PerModel = 10;

    private static ICallGateSubscriber<string, string>? resolvePlayerPath;

    // ---- on the character

    /// <summary>Your character: in GPose the copy that is standing there.</summary>
    public static GameObject* Me()
    {
        var o = Svc.ClientState.IsGPosing ? Svc.Objects[201] : null;
        o ??= Svc.Objects[0];
        return o == null ? null : (GameObject*)o.Address;
    }

    private static CharacterBase* ModelFor(GameObject* me, DyeSlot slot)
    {
        if (me == null || !me->IsCharacter()) return null;
        var body = (CharacterBase*)me->DrawObject;
        if (body == null || ((DrawObject*)body)->Object.GetObjectType() != FFXIVClientStructs.FFXIV.Client.Graphics.Scene.ObjectType.CharacterBase ||
            body->GetModelType() != CharacterBase.ModelType.Human) return null;
        if (!slot.IsWeapon) return body;
        return (CharacterBase*)((Character*)me)->DrawData.WeaponData[slot.DrawObject - DyeSlot.MainHand].DrawData.DrawObject;
    }

    /// <summary>What the character has in the slot right now. Set 0 means nothing.</summary>
    public static Gear Worn(GameObject* me, DyeSlot slot)
    {
        var model = ModelFor(me, slot);
        if (model == null || slot.IsBody) return default;
        if (slot.IsWeapon)
        {
            var w = (Weapon*)model;
            return new Gear(true, string.Empty, w->ModelSetId, w->SecondaryId, (byte)w->Variant, w->Stain0, w->Stain1);
        }
        var human = (Human*)model;
        var id = slot.IsGlasses ? human->GlassesModels[0] : human->EquipmentModels[slot.Index];
        return new Gear(true, string.Empty, id.Id, 0, id.Variant, id.Stain0, id.Stain1);
    }

    public static bool Wears(GameObject* me, DyeSlot slot, in Gear gear)
    {
        if (slot.IsBody) return ModelFor(me, slot) != null;
        var worn = Worn(me, slot);
        return worn.Applied && worn.Set == gear.Set && worn.Weapon == gear.Weapon && worn.Variant == gear.Variant;
    }

    private static MaterialResourceHandle* Handle(GameObject* me, DyeSlot slot, int material)
    {
        var model = ModelFor(me, slot);
        var at = slot.Index * PerModel + material;
        if (model == null || slot.Index >= model->SlotCount || at >= model->MaterialsSpan.Length) return null;
        return model->MaterialsSpan[at].Value;
    }

    public static Texture* LiveTexture(GameObject* me, DyeSlot slot, int material)
    {
        var model = ModelFor(me, slot);
        var at = slot.Index * PerModel + material;
        if (model == null || slot.Index >= model->SlotCount || at >= model->ColorTableTexturesSpan.Length) return null;
        return model->ColorTableTexturesSpan[at].Value;
    }

    public static List<GearMaterial> FromCharacter(GameObject* me, DyeSlot slot, byte stain1, byte stain2)
    {
        var found = new List<GearMaterial>();
        for (var i = 0; i < PerModel; i++)
        {
            var handle = Handle(me, slot, i);
            if (LiveTexture(me, slot, i) == null || LiveTable(handle, stain1, stain2) is not { } table) continue;
            found.Add(new GearMaterial(i, handle->FileName.ToString(), !IsLegacy(handle->ShpkName.ToString()), table));
        }
        return found;
    }

    /// <summary>The colors the game itself gives the material that is being worn, with the dyes it has on.</summary>
    public static Half[]? GameTable(GameObject* me, DyeSlot slot, int material)
    {
        var worn = Worn(me, slot);
        return LiveTable(Handle(me, slot, material), worn.Stain1, worn.Stain2);
    }

    private static Half[]? LiveTable(MaterialResourceHandle* handle, byte stain1, byte stain2)
    {
        if (handle == null || handle->DataSet == null || !handle->HasColorTable || handle->DataSetSize < DyeRow.TableBytes ||
            handle->ColorTableLength != DyeRow.TableHalves) return null;
        var table = new ReadOnlySpan<Half>(handle->DataSet, DyeRow.TableHalves).ToArray();
        if (handle->HasStainTable && handle->DataSetSize >= DyeRow.TableBytes + DyeRow.Rows * 4)
            fixed (Half* t = table)
            {
                var dyes = (ushort*)(handle->DataSet + DyeRow.TableBytes);
                if (stain1 != 0) handle->ReadStainingTemplate(dyes, stain1, t, 0);
                if (stain2 != 0) handle->ReadStainingTemplate(dyes, stain2, t, 1);
            }
        return table;
    }

    private static bool IsLegacy(string shader) => shader == "characterlegacy.shpk";

    // ---- from files

    /// <summary>The character's body type as the game writes it in file names, a four-digit number.</summary>
    public static ushort BodyCode(GameObject* me)
    {
        var body = ModelFor(me, DyeSlot.All[2]);
        return body == null ? (ushort)101 : ((Human*)body)->RaceSexId;
    }

    public static List<GearMaterial> FromFiles(DyeSlot slot, in Gear gear, ushort body, GlamourerLink link)
    {
        var found = new List<GearMaterial>();
        if (slot.IsBody || gear.Set == 0) return found;

        var accessory = !slot.IsWeapon && slot.Index is >= 5 and < 10;
        var id = $"{(slot.IsWeapon ? 'w' : accessory ? 'a' : 'e')}{gear.Set:D4}";
        var folder = slot.IsWeapon ? $"chara/weapon/{id}/obj/body/b{gear.Weapon:D4}" : $"chara/{(accessory ? "accessory" : "equipment")}/{id}";
        var imc = slot.IsWeapon ? $"{folder}/b{gear.Weapon:D4}.imc" : $"{folder}/{id}.imc";

        byte[]? model = null;
        if (slot.IsWeapon) model = Read($"{folder}/model/{id}b{gear.Weapon:D4}.mdl");
        else
            for (var c = body; model == null && c != 0; c = Fallback(c))
                model = Read($"{folder}/model/c{c:D4}{id}_{slot.Suffix}.mdl");
        if (model == null) return found;

        var part = slot.IsWeapon || slot.IsGlasses ? 0 : slot.Index % 5;
        var (set, sets) = MaterialSet(Read(imc), gear.Variant, part);
        var names = MaterialNames(model);
        for (var i = 0; i < Math.Min(names.Count, PerModel); i++)
        {
            // Names without a slash in front are complete paths; the skin has no colors of its own.
            if (names[i].Length == 0) continue;
            var path = names[i][0] == '/' ? $"{folder}/material/v{set:D4}{names[i]}" : names[i];
            var file = Read(path);
            // A mod can use another material set than the game's list says; then only one of the others has the file.
            for (var other = 1; file == null && names[i][0] == '/' && other <= Math.Max(sets, 20); other++)
                file = Read(path = $"{folder}/material/v{other:D4}{names[i]}");
            if (file != null && ParseMaterial(file, link, gear.Stain1, gear.Stain2) is { } m)
                found.Add(new GearMaterial(i, path, m.Dawntrail, m.Table));
        }
        return found;
    }

    private static byte[]? Read(string gamePath)
    {
        try
        {
            var path = gamePath;
            try { path = (resolvePlayerPath ??= Svc.PluginInterface.GetIpcSubscriber<string, string>("Penumbra.ResolvePlayerPath")).InvokeFunc(gamePath); }
            catch { /* Penumbra isn't running: the game's own file */ }
            if (Path.IsPathRooted(path)) return File.Exists(path) ? File.ReadAllBytes(path) : null;
            return Svc.Data.FileExists(path) ? Svc.Data.GetFile(path)?.Data : null;
        }
        catch (Exception ex)
        {
            Svc.Log.Debug(ex, $"[dyes] {gamePath}");
            return null;
        }
    }

    /// <summary>The body type whose gear is used when this one has no model of its own.</summary>
    public static ushort Fallback(ushort code) => code switch
    {
        101 => 0,
        104 or 201 => 101,
        904 or 1501 => 901,
        1104 or 1201 or 1204 => 1101,
        1304 or 1404 => 1301,
        _ when code % 10 == 4 => 104,
        _ when code / 100 % 2 == 0 => 201,
        _ => 101,
    };

    /// <summary>The material set of a variant from an .imc file, and how many variants the file has.</summary>
    public static (int Set, int Count) MaterialSet(byte[]? imc, int variant, int part)
    {
        if (imc == null || imc.Length < 4) return (1, 0);
        int count = BitConverter.ToUInt16(imc, 0), parts = System.Numerics.BitOperations.PopCount(BitConverter.ToUInt16(imc, 2));
        if (variant > count) variant = 0; // the default block comes first
        var at = 4 + (variant * parts + Math.Min(part, parts - 1)) * 6;
        return (at < imc.Length && imc[at] != 0 ? imc[at] : 1, count);
    }

    /// <summary>The materials of a model file, in the order the game numbers them.</summary>
    public static List<string> MaterialNames(byte[] mdl)
    {
        var names = new List<string>();
        try
        {
            var declarations = BitConverter.ToUInt16(mdl, 12);
            var at = 68 + declarations * 136;
            var stringSize = (int)BitConverter.ToUInt32(mdl, at + 4);
            var strings = at + 8;
            at = strings + stringSize;

            int U16(int offset) => BitConverter.ToUInt16(mdl, at + offset);
            int meshes = U16(4), attributes = U16(6), submeshes = U16(8), materials = U16(10);
            int elements = U16(24);
            int terrainShadowMeshes = mdl[at + 26];
            var extraLod = (mdl[at + 27] & 0x10) != 0;
            int terrainShadowSubmeshes = U16(38);

            var table = at + 56 + elements * 32 + 3 * 60 + (extraLod ? 3 * 40 : 0) + meshes * 36 + attributes * 4 +
                        terrainShadowMeshes * 20 + submeshes * 16 + terrainShadowSubmeshes * 12;
            for (var i = 0; i < materials; i++)
            {
                var start = strings + (int)BitConverter.ToUInt32(mdl, table + i * 4);
                var end = Array.IndexOf(mdl, (byte)0, start);
                names.Add(Encoding.UTF8.GetString(mdl, start, end - start));
            }
        }
        catch (Exception ex) when (ex is ArgumentException or IndexOutOfRangeException)
        {
            names.Clear();
        }
        return names;
    }

    /// <summary>The color table in a material file, or null when it has none of the current size.</summary>
    public static (bool Dawntrail, Half[] Table)? ParseMaterial(byte[] mtrl, GlamourerLink link, byte stain1, byte stain2)
    {
        if (mtrl.Length < 16) return null;
        int U16(int offset) => BitConverter.ToUInt16(mtrl, offset);
        int dataSize = U16(6), stringSize = U16(8), shader = U16(10);
        var strings = 16 + (mtrl[12] + mtrl[13] + mtrl[14]) * 4;
        var extra = strings + stringSize;
        var data = extra + mtrl[15];
        if (mtrl[15] < 2 || dataSize < DyeRow.TableBytes || data + dataSize > mtrl.Length) return null;

        var flags = U16(extra);
        if ((flags & 0x4) == 0 || (flags >> 4 & 0xFF) != 0x53) return null;

        var end = Array.IndexOf(mtrl, (byte)0, strings + shader);
        var dawntrail = !IsLegacy(Encoding.UTF8.GetString(mtrl, strings + shader, end - strings - shader));
        var table = MemoryMarshal.Cast<byte, Half>(mtrl.AsSpan(data, DyeRow.TableBytes)).ToArray();
        if ((flags & 0x8) != 0 && dataSize >= DyeRow.TableBytes + DyeRow.Rows * 4)
            link.ApplyDyes(table, mtrl.AsSpan(data + DyeRow.TableBytes, DyeRow.Rows * 4), dawntrail, stain1, stain2);
        return (dawntrail, table);
    }
}
