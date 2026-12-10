namespace Teuria.OnlineCoOp;

public enum PacketType : byte
{
    Welcome,
    Hello,
    Lobby,
    StartRun,
    Actions,
    StatusDelta,
    EndTurn,
    EndTurnVotes,
    EndTurnResolved,
    MapVote,
    MapVotes,
    MapTravel,
    ArtifactGained,
    ArtifactLost,
    ChoicePick,
    ChoiceResolved,
    NodeDialogue,
    CombatReady,
    CombatGo,
    Chat,
    HandSnapshot,
    CardSuggestion,
    ChecksumRequest,
    Checksum,
    ResyncRequest,
    ResyncState,
    SyncResult,
    ChoiceVote,
    ChoiceVotes,
    ChoiceDecide,
    DialogueScript,
    DialogueAdvance,
    HullDelta,
    LobbyConfig,
    DeckSnapshot,
    Abandon,
    CrewLeft,
    ShipLost,
    LobbyReady
}

public enum RejectReason : byte
{
    Full,
    Version,
    Password,
    Started
}

public static class NetConstants
{
    public const string ConnectionKey = "Teuria.OnlineCoOp/14";
    public const int DefaultPort = 7778;
    public const int MaxPlayers = 3;
    public const int MaxPasswordLength = 24;
    public const byte HostIndex = 0;
    public const double EnemyScalingPerExtraPlayer = 0.75;
}
