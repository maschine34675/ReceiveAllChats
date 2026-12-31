using ChatShared;
using EFT.UI.Chat;
using HarmonyLib;
using SPTushonka.Reflection.Il2Cpp;
using SPTushonka.Reflection.Patching;
using System;
using System.Collections.Generic;
using System.Reflection;
using EFT;

namespace ReceiveAllChats.Patches;

internal sealed class ReceiveAllFromAllChatsPatch : ModulePatch
{
    private static bool _collecting;
    private static DialogueChatMessage[] _lastCollectedMessages;

    internal static bool IsCollecting => _collecting;
    internal static IReadOnlyList<DialogueChatMessage> LastCollectedMessages => _lastCollectedMessages;
    internal static void ConsumeLastCollectedMessages() => _lastCollectedMessages = null;

    protected override MethodBase GetTargetMethod() =>
        AccessTools.Method(typeof(ChatScreen), nameof(ChatScreen.TransferAll));

    [PatchPrefix]
    private static bool Prefix(ChatScreen __instance)
    {
        Plugin.LogDebug("Receive-all button clicked.");
        Collect(__instance, GameFields.SocialNetworkOf(__instance));
        return false;
    }

    private static async void Collect(ChatScreen chatScreen, SocialNetwork socialNetwork)
    {
        if (_collecting)
        {
            Plugin.LogDebug("Ignored receive-all click because collection is already running.");
            return;
        }

        _collecting = true;
        _lastCollectedMessages = null;
        try
        {
            var messages = await AttachmentCollector.CollectAllMessages(socialNetwork);
            Plugin.LogDebug($"Collector returned {messages.Length} reward message(s).");
            _lastCollectedMessages = messages;
            if (messages.Length > 0)
            {
                Plugin.LogDebug("Opening transfer/reward handling screen.");
                OpenRewards(chatScreen, messages);
            }
            else
            {
                Plugin.LogDebug("No reward messages found; nothing to open.");
            }
        }
        catch (Exception exception)
        {
            Plugin.Log.LogError($"Failed to collect attachments: {exception}");
        }
        finally
        {
            _collecting = false;
        }
    }
    private static async void OpenRewards(ChatScreen chatScreen, DialogueChatMessage[] messages)
    {
        try
        {
            await chatScreen.ProcessRewards(messages).AsManaged();
        }
        catch (Exception exception)
        {
            Plugin.Log.LogError($"Failed to open the collected rewards: {exception}");
        }
    }
}
