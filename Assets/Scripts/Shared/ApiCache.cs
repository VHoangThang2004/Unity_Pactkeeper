using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;

/// <summary>
/// Remembers what the backend answered, so the unit screens don't ask again when nothing changed. BackendConfig.SetHeaders shows it
/// every request: one that changes something throws away the answers it could have made old. Definitions stay until the game closes.
/// </summary>
public static class ApiCache
{
    private const float MaxAge = 300f; // for changes the game can't see, like the same account on another computer

    private static readonly Dictionary<string, (string text, float at)> Answers = new();
    private static readonly List<UnityWebRequest> Changes = new(); // still on their way
    private static int _changesSeen;

    public static void Watch(UnityWebRequest request)
    {
        if (request.method == UnityWebRequest.kHttpVerbGET) return;
        _changesSeen++;
        Changes.RemoveAll(IsOver);
        Changes.Add(request);

        // The squad and the equipment don't touch each other; everything else (gacha, shop, rewards, login) may change both
        bool squad = request.url.Contains("/TeamLoadout"), equipment = request.url.Contains("/PlayerProfile/unit/");
        if (!equipment) Answers.Remove("TeamLoadout");
        if (!squad) Answers.Remove("PlayerProfile");
    }

    public static string Get(string path) =>
        Answers.TryGetValue(path, out var answer) && (IsDefinition(path) || Time.realtimeSinceStartup - answer.at < MaxAge) ? answer.text : null;

    public static void Put(string path, string text) => Answers[path] = (text, Time.realtimeSinceStartup);

    /// <summary>The answers in the order of the paths, or null if one is missing. Asks only for what it doesn't know, all at the same time.</summary>
    public static IEnumerator Load(BackendConfig config, string token, string[] paths, Action<string[]> done)
    {
        string[] texts = Array.ConvertAll(paths, Get);
        var requests = new UnityWebRequest[paths.Length];
        int changesBefore = _changesSeen;
        bool quiet = Changes.TrueForAll(IsOver);
        for (int i = 0; i < paths.Length; i++)
        {
            if (texts[i] != null) continue;
            requests[i] = UnityWebRequest.Get($"{config.backendUrl}/api/{paths[i]}");
            requests[i].timeout = 15;
            config.SetHeaders(requests[i], token);
            requests[i].SendWebRequest();
        }

        for (int i = 0; i < paths.Length; i++)
        {
            if (requests[i] == null) continue;
            while (!requests[i].isDone) yield return null;
            if (requests[i].result == UnityWebRequest.Result.Success) texts[i] = requests[i].downloadHandler.text;
            else Debug.LogError($"[ApiCache] GET {paths[i]}: {requests[i].error}");
            requests[i].Dispose();
        }

        quiet &= changesBefore == _changesSeen; // otherwise the answer may be from before the change: use it, but don't keep it
        for (int i = 0; i < paths.Length; i++)
            if (requests[i] != null && texts[i] != null && (quiet || IsDefinition(paths[i]))) Put(paths[i], texts[i]);

        done(Array.TrueForAll(texts, text => text != null) ? texts : null);
    }

    private static bool IsDefinition(string path) => path.EndsWith("Definition");

    private static bool IsOver(UnityWebRequest request)
    {
        try { return request.isDone; }
        catch (Exception) { return true; } // already disposed
    }
}
