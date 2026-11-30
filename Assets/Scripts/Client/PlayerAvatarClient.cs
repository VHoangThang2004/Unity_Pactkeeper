using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Networking;

public static class PlayerAvatarClient
{
    [Serializable]
    class AvatarResponse
    {
        public string playerId;
        public int avatarId;
    }

    public static IEnumerator Fetch(BackendConfig config, string playerId, Action<int> onSuccess, Action onFail = null)
    {
        if (config == null || string.IsNullOrEmpty(playerId))
        {
            onFail?.Invoke();
            yield break;
        }

        string url = $"{config.backendUrl}/api/playerprofile/avatar/{UnityWebRequest.EscapeURL(playerId)}";
        using var request = UnityWebRequest.Get(url);
        config.SetHeaders(request, PlayerSession.Token);
        yield return request.SendWebRequest();

        if (request.result != UnityWebRequest.Result.Success)
        {
            Debug.LogWarning($"[Avatar] Fetch failed for {playerId}: {request.error}");
            onFail?.Invoke();
            yield break;
        }

        var body = JsonUtility.FromJson<AvatarResponse>(request.downloadHandler.text);
        onSuccess?.Invoke(body != null ? body.avatarId : 0);
    }
}
