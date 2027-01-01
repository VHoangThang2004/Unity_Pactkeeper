using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

/// <summary>An attack that is ordered but has not landed yet. Both players see it.</summary>
public struct AttackOrder : INetworkSerializable
{
    public int UnitId;
    public int SkillId;
    public Vector3Int[] Cells; // where it would land right now (it follows a moved attacker), the aimed cell first

    public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
    {
        serializer.SerializeValue(ref UnitId);
        serializer.SerializeValue(ref SkillId);
        if (!serializer.IsReader) Cells ??= System.Array.Empty<Vector3Int>();
        serializer.SerializeValue(ref Cells);
    }
}

public struct TimelineData : INetworkSerializable
{
    public int currentInstant;
    public int maxInstant;
    public int flag;
    public int consecutivePassInstants;
    public bool isPaused;
    public MatchEvent[] events; // everything that happened so far, oldest first; never shortened
    public AttackOrder[] attackOrders; // in the order they will land
    //removed ready units (client can process the data themselves, units data already included in session snapshot data)

    public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
    {
        serializer.SerializeValue(ref currentInstant);
        serializer.SerializeValue(ref maxInstant);
        serializer.SerializeValue(ref flag);
        serializer.SerializeValue(ref consecutivePassInstants);
        serializer.SerializeValue(ref isPaused);
        if (!serializer.IsReader) { attackOrders ??= System.Array.Empty<AttackOrder>(); events ??= System.Array.Empty<MatchEvent>(); }
        serializer.SerializeValue(ref events);
        serializer.SerializeValue(ref attackOrders);
    }
}
