using EFT.UI;
using EFT.UI.Chat;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using System.Reflection;
using EFT;
using ChatShared;
using MessageUpdate = Il2CppSystem.Collections.Generic.KeyValuePair<ChatShared.UpdatableChatDialogue, ChatShared.DialogueChatMessage>;

namespace ReceiveAllChats.Patches;

internal sealed class ReceiveAllButtonVisibilityPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod() =>
        AccessTools.Method(typeof(ChatMessageSendBlock), nameof(ChatMessageSendBlock.UpdateRewards));

    [PatchPostfix]
    private static void Postfix(ChatMessageSendBlock __instance) => Apply(__instance);

    internal sealed class OnGlobalMessagePatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.Method(typeof(ChatMessageSendBlock), nameof(ChatMessageSendBlock.LastMessageUpdatedHandler));
        [PatchPostfix]
        private static void Postfix(ChatMessageSendBlock __instance, MessageUpdate dialogue)
        {
            if (dialogue.Value.HasRewards)
            {
                __instance.enabled = true;
            }
        }
    }

    internal sealed class UpdatePatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.Method(typeof(ChatMessageSendBlock), nameof(ChatMessageSendBlock.Update));

        [PatchPostfix]
        private static void Postfix(ChatMessageSendBlock __instance) => Apply(__instance);
    }

    private static void Apply(ChatMessageSendBlock block)
    {
        var socialNetwork = GameFields.SocialNetworkOf(block);
        var receiveAllButton = block._receiveAllButton;
        if (socialNetwork == null || receiveAllButton == null)
        {
            return;
        }

        AttachmentCollector.EnsureCompleteDialogueList(socialNetwork);
        var hasAttachments = AttachmentCollector.HasPendingAttachments(socialNetwork);
        receiveAllButton.gameObject.SetActive(hasAttachments);
        receiveAllButton.Interactable = hasAttachments && !ReceiveAllFromAllChatsPatch.IsCollecting;

        if (hasAttachments)
        {
            block.CalculateEndStorageTime(null);
            block.EnableBlock();
        }
        else
        {
            block.DisableBlock();
        }
    }
}
