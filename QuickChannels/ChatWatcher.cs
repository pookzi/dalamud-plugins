using System;
using System.Text;
using Dalamud.Game.Chat;
using Dalamud.Game.Text;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.System.String;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;
using FFXIVClientStructs.FFXIV.Client.UI.Shell;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace QuickChannels;

/// <summary>
/// Switches channel while typing: "/p" and a space goes to party chat at once and empties the text box.
/// "/r" and a space goes to the last person who whispered.
/// Only reacts to what is typed, and only ever sends the bare channel command, never a message.
/// </summary>
internal sealed unsafe class ChatWatcher
{
    private readonly Configuration config;
    private byte[] last = Array.Empty<byte>();
    private byte[] eaten = Array.Empty<byte>();
    // The last person who whispered; empty after a reload, then the game's own list of whispers is used.
    private (string Name, uint World) whisperer = ("", 0);
    private const ushort ReplyReason = 2;

    public ChatWatcher(Configuration config) => this.config = config;

    /// <summary>What went wrong, if anything. No typed text in here.</summary>
    public string? Problem { get; private set; }

    public void Start()
    {
        Problem = null;
        last = eaten = Array.Empty<byte>();
        Svc.Framework.Update += OnUpdate;
        Svc.Chat.ChatMessage += OnMessage;
    }

    public void Stop()
    {
        Svc.Framework.Update -= OnUpdate;
        Svc.Chat.ChatMessage -= OnMessage;
    }

    private void OnMessage(IHandleableChatMessage message)
    {
        if (message.LogKind != XivChatType.TellIncoming) return;
        foreach (var payload in message.Sender.Payloads)
            if (payload is PlayerPayload player) whisperer = (player.PlayerName, player.World.RowId);
    }

    /// <summary>Aims whispers at the last person who whispered, the way "Send Tell" does. False when there is nobody.</summary>
    private bool Reply()
    {
        var known = AcquaintanceModule.Instance();
        var shell = RaptureShellModule.Instance();
        if (known == null || shell == null) return false;
        for (var i = 0; i < Math.Min((int)known->NumTellHistoryEntries, known->TellHistory.Length); i++)
        {
            var person = known->GetTellHistory(i);
            if (person == null || person->Name.Length == 0) continue;
            if (whisperer.Name.Length > 0 && (person->WorldId != whisperer.World || person->Name.ToString() != whisperer.Name)) continue;
            if (person->ContentId != 0 &&
                shell->SetContextTellTarget(&person->Name, &person->WorldName, person->WorldId, person->AccountId, person->ContentId, ReplyReason, true)) return true;
            Run($"/tell {person->Name}@{person->WorldName}");
            return true;
        }
        if (whisperer.Name.Length == 0 || !Svc.Data.GetExcelSheet<Lumina.Excel.Sheets.World>().TryGetRow(whisperer.World, out var world)) return false;
        Run($"/tell {whisperer.Name}@{world.Name.ExtractText()}");
        return true;
    }

    private void OnUpdate(IFramework framework)
    {
        if (Problem != null) return;
        try
        {
            Check();
        }
        catch (Exception ex)
        {
            Problem = ex.ToString();
            Svc.Log.Error(ex, "stopped after an error");
        }
    }

    private void Check()
    {
        var log = (AddonChatLog*)Svc.GameGui.GetAddonByName("ChatLog", 1).Address;
        if (!config.On || !Ready((AtkUnitBase*)log) || log->TextInput == null) return;
        var input = log->TextInput;
        var now = input->RawString.AsSpan();
        if (now.SequenceEqual(last)) return;
        var before = last;
        last = now.ToArray();

        var atk = RaptureAtkModule.Instance();
        if (atk == null) return;
        var typing = &atk->AtkModule.TextInput;
        if (typing->TargetTextInputEventInterface != &input->AtkTextInputEventInterface)
        {
            // Leaving the box can bring back the command that was already used.
            if (eaten.Length > 0 && now.SequenceEqual(eaten)) Empty(input, null);
            return;
        }
        // Grown by typing. Deleting a message back to its command is not a new command.
        if (last.Length <= before.Length) return;
        var text = Encoding.UTF8.GetString(last);
        if (config.Reply && Typed.IsReply(text))
        {
            var used = last;
            if (!Reply())
            {
                Svc.Chat.Print("Nobody has whispered you yet.");
                return;
            }
            eaten = used;
            Empty(input, typing);
            return;
        }
        var command = Typed.Command(text);
        if (command == null) return;

        eaten = last;
        Empty(input, typing);
        Run(command);
    }

    /// <summary>Empties the box with the cursor at the start; it stays open for typing on.</summary>
    private void Empty(AtkComponentTextInput* input, AtkTextInput* typing)
    {
        input->SetText("");
        input->CursorPos = input->SelectionStart = input->SelectionEnd = 0;
        last = Array.Empty<byte>();
        if (typing == null) return;
        // The game keeps its own copies while the box is open.
        typing->CursorPos = typing->SelectionStart = typing->SelectionEnd = typing->TextLength = 0;
        typing->RawTextBeforeSelection.Clear();
        typing->RawSelectedText.Clear();
        typing->RawTextAfterSelection.Clear();
        typing->RawInputString.Clear();
        typing->EvaluatedTextBeforeSelection.Clear();
        typing->EvaluatedSelectedText.Clear();
        typing->EvaluatedTextAfterSelection.Clear();
        typing->EvaluatedInputString.Clear();
    }

    private static bool Ready(AtkUnitBase* addon) =>
        addon != null && addon->RootNode != null && addon->UldManager.NodeList != null &&
        addon->UldManager.LoadedState == AtkLoadState.Loaded;

    /// <summary>Gives the game a bare channel command, as if it was typed. Without a message it only switches the channel.</summary>
    private static void Run(string command) => Svc.Framework.RunOnTick(() =>
    {
        var ui = UIModule.Instance();
        if (ui == null) return;
        var line = Utf8String.FromString(command);
        ui->ProcessChatBoxEntry(line);
        line->Dtor(true);
    });
}
