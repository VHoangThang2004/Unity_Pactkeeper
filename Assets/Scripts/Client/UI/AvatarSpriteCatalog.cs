using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Cross-scene sprite resolver + runtime friend avatar cache using Assets/Resources/UI/AvatarCatalog.asset.
/// Allows 14_Chat and any other scene to display player avatars identically to 3_MainMenu's Friends & Profile tabs.
/// </summary>
[CreateAssetMenu(fileName = "AvatarCatalog", menuName = "Pactkeeper/UI/Avatar Catalog")]
public class AvatarSpriteCatalog : ScriptableObject
{
    public const string ResourcePath = "UI/AvatarCatalog";

    [SerializeField] private Sprite[] avatars = new Sprite[0];
    [SerializeField] private Sprite defaultAvatar;

    private static AvatarSpriteCatalog _instance;
    private static readonly Dictionary<string, int> _friendAvatarIdCache = new Dictionary<string, int>(System.StringComparer.Ordinal);

    public static AvatarSpriteCatalog Instance
    {
        get
        {
            if (_instance == null)
                _instance = Resources.Load<AvatarSpriteCatalog>(ResourcePath);
            return _instance;
        }
    }

    public Sprite GetAvatar(int avatarId)
    {
        if (avatars == null || avatarId <= 0 || avatarId > avatars.Length)
            return null;
        return avatars[avatarId - 1];
    }

    public static Sprite ResolveAvatar(int avatarId)
    {
        if (avatarId <= 0)
            return null;
        return Instance != null ? Instance.GetAvatar(avatarId) : null;
    }

    // ID 0 is the server's default avatar.
    public static Sprite ResolveAvatarOrDefault(int avatarId)
    {
        return avatarId > 0 ? ResolveAvatar(avatarId) : Instance != null ? Instance.defaultAvatar : null;
    }

    public static void CacheFriendAvatar(string playerId, int avatarId)
    {
        if (string.IsNullOrEmpty(playerId) || avatarId < 0)
            return;
        _friendAvatarIdCache[playerId] = avatarId;
    }

    public static bool TryGetCachedFriendAvatar(string playerId, out int avatarId)
    {
        avatarId = 0;
        if (string.IsNullOrEmpty(playerId))
            return false;
        return _friendAvatarIdCache.TryGetValue(playerId, out avatarId) && avatarId >= 0;
    }
}
