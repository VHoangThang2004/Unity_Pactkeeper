using Unity.Netcode;

/// <summary>
/// Story battles where the player picks from lent units before the fight: how many, from whom, and against whom.
/// pick 0 = a normal prep with the player's own units.
/// </summary>
public struct LineupData : INetworkSerializable
{
    public int pick;
    public UnitData[] roster, enemies; // enemies stand on their real tiles

    public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
    {
        serializer.SerializeValue(ref pick);
        Units(serializer, ref roster);
        Units(serializer, ref enemies);
    }

    private static void Units<T>(BufferSerializer<T> serializer, ref UnitData[] units) where T : IReaderWriter
    {
        int count = units?.Length ?? 0;
        serializer.SerializeValue(ref count);
        if (serializer.IsReader) units = new UnitData[count];
        for (int i = 0; i < count; i++)
        {
            units[i] ??= new UnitData();
            units[i].NetworkSerialize(serializer);
        }
    }
}
