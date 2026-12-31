using ChatShared;
using Comfort.Common;
using EFT.UI;
using ReceiveAllChats.Shared;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using EFT;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using SPTushonka.Common.Http;
using SPTushonka.Reflection.Il2Cpp;
using System.Text.Json;

namespace ReceiveAllChats;

internal static class AttachmentCollector
{
    private const string ServerAggregationRoute = ReceiveAllChatsProtocol.GetAllAttachmentsRoute;

    private static readonly TimeSpan ListRetryDelay = TimeSpan.FromSeconds(30);

    private static SocialNetwork _listRequestedFor;
    private static DateTime _listRetryAfter;

    public static bool HasPendingAttachments(SocialNetwork socialNetwork) =>
        socialNetwork.Dialogues.Any(d =>
            d.Type != EMessageType.GlobalChat
            && (d.AttachmentsNew > 0 || d.HasMessagesWithRewards || HasCollectableMessage(d)));
    private static bool HasCollectableMessage(UpdatableChatDialogue dialogue)
    {
        var messages = dialogue.ChatMessages;
        for (var i = 0; i < messages.Count; i++)
        {
            var message = messages[i];
            if (message.Items?.Stash.Grid.ContainedItems.Count > 0 && message.DisplayRewardStatus)
            {
                return true;
            }
        }

        return false;
    }
    public static void EnsureCompleteDialogueList(SocialNetwork socialNetwork)
    {
        if (socialNetwork.FullyRead
            || (Equals(_listRequestedFor, socialNetwork) && DateTime.UtcNow < _listRetryAfter))
        {
            return;
        }

        _listRequestedFor = socialNetwork;
        _listRetryAfter = DateTime.UtcNow + ListRetryDelay;
        _ = LoadCompleteDialogueList(socialNetwork);
    }

    public static async Task<DialogueChatMessage[]> CollectAllMessages(SocialNetwork socialNetwork)
    {
        if (socialNetwork == null)
        {
            Plugin.LogWarning("The social network was null while collecting attachments.");
            return Array.Empty<DialogueChatMessage>();
        }

        var stopwatch = Stopwatch.StartNew();
        var initialDialogueCount = socialNetwork.Dialogues.Count();
        Plugin.LogDebug($"Collect started. initialDialogues={initialDialogueCount}, fullyRead={socialNetwork.FullyRead}, updating={socialNetwork.MessageListUpdating}");
        var serverMessages = await TryCollectFromServer(socialNetwork);
        if (serverMessages != null)
        {
            ApplyServerResult(socialNetwork, serverMessages);
            Plugin.LogDebug($"Collect finished via server aggregation. messages={serverMessages.Length}, elapsedMs={stopwatch.ElapsedMilliseconds}");
            return serverMessages;
        }

        Plugin.LogDebug("Server aggregation unavailable; falling back to dialogue-list scanning.");

        if (!socialNetwork.FullyRead && !await LoadCompleteDialogueList(socialNetwork))
        {
            Plugin.LogWarning("The complete dialogue list could not be loaded; scanning currently loaded dialogues.");
        }
        var dialogues = socialNetwork.Dialogues
            .Where(d => d.Type != EMessageType.GlobalChat)
            .ToList();

        var flaggedDialogues = dialogues.Count(d => d.AttachmentsNew > 0 || d.HasMessagesWithRewards);
        Plugin.LogDebug($"Scanning dialogues. totalNonGlobal={dialogues.Count}, flagged={flaggedDialogues}, fullyRead={socialNetwork.FullyRead}, updating={socialNetwork.MessageListUpdating}, maxConcurrent={Plugin.MaxConcurrentRequests}, timeoutMs={Plugin.TimeoutMilliseconds}");

        var results = new DialogueChatMessage[dialogues.Count][];
        using (var semaphore = new SemaphoreSlim(Plugin.MaxConcurrentRequests))
        {
            var tasks = dialogues.Select(async (dialogue, index) =>
            {
                await semaphore.WaitAsync();
                try
                {
                    results[index] = await FetchDialogAttachments(socialNetwork, dialogue);
                }
                finally
                {
                    semaphore.Release();
                }
            });

            await Task.WhenAll(tasks);
        }

        var allMessages = new List<DialogueChatMessage>();
        var timedOutRequests = 0;
        var dialoguesWithRewards = 0;
        var staleCounters = 0;

        for (var i = 0; i < dialogues.Count; i++)
        {
            if (results[i] == null)
            {
                timedOutRequests++;
                continue;
            }

            if (results[i].Length > 0)
            {
                dialoguesWithRewards++;
                allMessages.AddRange(results[i]);
                Plugin.LogDebug($"Dialogue returned rewards. id={dialogues[i]._id}, type={dialogues[i].Type}, attachmentsNew={dialogues[i].AttachmentsNew}, hasRewardsMarker={dialogues[i].HasMessagesWithRewards}, messages={results[i].Length}");
            }
            else if (dialogues[i].AttachmentsNew > 0)
            {
                dialogues[i].AttachmentsNew = 0;
                dialogues[i].OnDialogueAttachmentsChanged.Invoke();
                staleCounters++;
                Plugin.LogDebug($"Cleared stale attachment counter. id={dialogues[i]._id}, type={dialogues[i].Type}");
            }
        }

        Plugin.LogDebug($"Collect finished. messages={allMessages.Count}, scannedDialogues={dialogues.Count}, dialoguesWithRewards={dialoguesWithRewards}, timedOutRequests={timedOutRequests}, staleCounters={staleCounters}, fullyRead={socialNetwork.FullyRead}, elapsedMs={stopwatch.ElapsedMilliseconds}");
        return allMessages.ToArray();
    }

    private static async Task<DialogueChatMessage[]> TryCollectFromServer(SocialNetwork socialNetwork)
    {
        if (!Plugin.UseServerAggregation)
        {
            Plugin.LogDebug("Server aggregation disabled via config.");
            return null;
        }

        if (!(socialNetwork._session is ClientBackendSession session))
        {
            Plugin.LogDebug($"Session does not expose the backend request pipeline. sessionType={socialNetwork._session?.GetType().Name ?? "null"}");
            return null;
        }

        try
        {
            var request = RequestAllAttachments(session);
            if (await Task.WhenAny(request, Task.Delay(Plugin.TimeoutMilliseconds)) != request)
            {
                Plugin.LogWarning("The server aggregation request timed out; falling back to dialogue-list scanning.");
                return null;
            }

            return await request;
        }
        catch (Exception exception)
        {
            Plugin.LogDebug($"Server aggregation request failed (server mod missing?). error={exception.Message}");
            return null;
        }
    }
    private static async Task<bool> IsServerModInstalled()
    {
        using var answer = JsonDocument.Parse(await RequestHandler.GetJsonAsync("/launcher/v2/mods"));
        return answer.RootElement.GetProperty("Response").EnumerateObject()
            .Any(mod => mod.Value.GetProperty("ModGuid").GetString() == ReceiveAllChatsProtocol.ModGuid);
    }
    private static async Task<DialogueChatMessage[]> RequestAllAttachments(ClientBackendSession session)
    {
        if (!await IsServerModInstalled())
        {
            Plugin.LogDebug("The server mod is not installed.");
            return null;
        }

        var parameters = new Il2CppSystem.Collections.Generic.Dictionary<string, string>();
        parameters.Add("dialogId", "all");
        var request = new SendRequest
        {
            Url = session._backendUrls.Messaging + ServerAggregationRoute,
            Params = parameters,
            Retries = SendRequest.NoRetries,
            HandlingMode = ERequestHandlingMode.Ignore,
        };

        var list = await session.Send<ChatMessagesList>(request).AsManaged();
        return list?.messages?.ToArray() ?? Array.Empty<DialogueChatMessage>();
    }

    private static void ApplyServerResult(SocialNetwork socialNetwork, DialogueChatMessage[] messages)
    {
        var rewardDialogueIds = new HashSet<string>(messages
            .Select(message => GetDialogueIdFromMessage(message, socialNetwork))
            .Where(id => id != null));

        var staleCounters = 0;
        foreach (var dialogue in socialNetwork.Dialogues.Where(d => d.Type != EMessageType.GlobalChat).ToList())
        {
            if (rewardDialogueIds.Contains(dialogue._id))
            {
                dialogue.HasMessagesWithRewards = true;
                continue;
            }

            if (dialogue.AttachmentsNew > 0 || dialogue.HasMessagesWithRewards)
            {
                dialogue.AttachmentsNew = 0;
                dialogue.HasMessagesWithRewards = false;
                dialogue.OnDialogueAttachmentsChanged.Invoke();
                staleCounters++;
            }
        }

        if (staleCounters > 0)
        {
            Plugin.LogDebug($"Cleared stale attachment counters after server aggregation. staleCounters={staleCounters}");
        }
    }

    private static string GetDialogueIdFromMessage(DialogueChatMessage message, SocialNetwork socialNetwork)
    {
        if (message.Member != null)
        {
            return message.Member.Id;
        }

        if (message.Type == EMessageType.SystemMessage)
        {
            return socialNetwork.SystemMember.Id;
        }

        return null;
    }
    private static async Task<bool> LoadCompleteDialogueList(SocialNetwork socialNetwork)
    {
        var beforeCount = socialNetwork.Dialogues.Count();
        var load = RequestAndApplyDialogueList(socialNetwork);
        if (await Task.WhenAny(load, Task.Delay(Plugin.TimeoutMilliseconds)) != load)
        {
            Plugin.LogDebug("Dialogue list request timed out.");
            return false;
        }

        Plugin.LogDebug($"Loaded the complete dialogue list. success={load.Result}, before={beforeCount}, after={socialNetwork.Dialogues.Count()}");
        return load.Result;
    }

    private static async Task<bool> RequestAndApplyDialogueList(SocialNetwork socialNetwork)
    {
        var holdsPaging = !socialNetwork.MessageListUpdating;
        if (holdsPaging)
        {
            socialNetwork.MessageListUpdating = true;
        }
        try
        {
            var rooms = await RequestDialogueList(socialNetwork);
            if (rooms == null)
            {
                return false;
            }
            foreach (var room in rooms.OrderBy(room => room.pinned))
            {
                socialNetwork.CreateDialogue(room);
            }
            socialNetwork.FullyRead = true;
            RedrawAfterListLoad(socialNetwork);
            return true;
        }
        catch (Exception exception)
        {
            Plugin.LogWarning($"Could not load the dialogue list: {exception}");
            return false;
        }
        finally
        {
            if (holdsPaging)
            {
                socialNetwork.MessageListUpdating = false;
            }
        }
    }
    private static async Task<IEnumerable<ChatRoomInformation>> RequestDialogueList(SocialNetwork socialNetwork)
    {
        var result = await socialNetwork._session.ChatGetDialogList(int.MaxValue, 0).AsManaged();
        if (result.Succeed && result.Value != null)
        {
            return result.Value;
        }

        Plugin.LogDebug($"Dialogue list request failed. error={result.Error}");
        return null;
    }
    private static void RedrawAfterListLoad(SocialNetwork socialNetwork)
    {
        socialNetwork.SelectedDialogue?.OnDialogueAttachmentsChanged.Invoke();
        if (MonoBehaviourSingleton<PreloaderUI>.Instantiated)
        {
            MonoBehaviourSingleton<PreloaderUI>.Instance.MenuTaskBar.SetNewMessagesCount();
        }
    }

    private static async Task<DialogueChatMessage[]> FetchDialogAttachments(SocialNetwork socialNetwork, UpdatableChatDialogue dialogue)
    {
        var dialogId = dialogue._id;
        var tcs = new TaskCompletionSource<DialogueChatMessage[]>();
        socialNetwork.AllAttachmentsFromDialog(dialogId, new Action<Il2CppReferenceArray<DialogueChatMessage>>(messages => tcs.TrySetResult(messages?.ToArray() ?? Array.Empty<DialogueChatMessage>())));
        var completed = await Task.WhenAny(tcs.Task, Task.Delay(Plugin.TimeoutMilliseconds)) == tcs.Task;
        if (!completed)
        {
            Plugin.LogWarning($"Timed out fetching attachments. id={dialogId}, type={dialogue.Type}, attachmentsNew={dialogue.AttachmentsNew}, hasRewardsMarker={dialogue.HasMessagesWithRewards}");
            return null;
        }

        return tcs.Task.Result;
    }
}
