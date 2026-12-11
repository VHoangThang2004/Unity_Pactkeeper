using UnityEngine;

[CreateAssetMenu(fileName = "MatchConfig", menuName = "SRPG/Match Config")]
public class MatchConfig : ScriptableObject
{
    [Header("Timeline")]
    public int maxInstant = 100;

    [Header("Decision Timeouts")]
    public float actWaitWindowPerInstantPerReadyUnit = 15f;
    [Tooltip("Every time a team's turn opens, its decision time is topped up to at least this many seconds")]
    public int minWaitPerTurn = 10;
    public int maxWaitDurationMultiplier = 5;
    public float overtimePerTeam = 200f;

    [Header("SP Regen")]
    public int conseRegenCap = 3;

    [Header("Command Log")]
    public int maxLogCount = 10;

    [Header("Client Visuals")]
    [Tooltip("Max seconds the server waits for clients to finish showing a snapshot before moving on")]
    public float clientVisualsTimeout = 20f;

    [Header("Session")]
    public int requiredClients = 2;
    public float postInitGracePeriod = 3f;

    [Header("Formation Prep")]
    public float prepDuration = 120f;
}