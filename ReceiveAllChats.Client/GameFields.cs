using System.Collections.Generic;
using ChatShared;
using EFT;
using EFT.UI;
using EFT.UI.Chat;

namespace ReceiveAllChats;
internal static class GameFields
{
    internal static SocialNetwork SocialNetworkOf(ChatScreen screen) => screen._social;
    internal static SocialNetwork SocialNetworkOf(ChatMessageSendBlock block)
    {
        var chatScreen = MonoBehaviourSingleton<CommonUI>.Instance?.ChatScreen;
        return chatScreen == null ? null : chatScreen._social;
    }

    internal static UpdatableChatDialogue DialogueOf(DialogueView view) => view._dialogue;

    internal static IEnumerable<DialogueChatMessage> MessagesOf(TransferItemsScreen screen) => screen._messages;

    internal static ItemUiContext ItemUiContextOf(TransferItemsScreen screen) => screen._itemUiContext;
}
