namespace LoomCoop.Core;

public static class RoomRoster
{
    // XvX permits starting an owned world without creating a Steam lobby.
    // An empty response from an existing/joined lobby must still fail closed.
    public static ulong[] ForSession(ulong[] members, ulong local, bool ownedSoloSession, bool joinedRoom, ulong lobbyId) =>
        members.Length == 0 && local != 0 && ownedSoloSession && !joinedRoom && lobbyId == 0
            ? new[] { local } : members;
    public static ulong OwnerForSession(ulong owner, ulong local, bool ownedSoloSession, bool joinedRoom, ulong lobbyId) =>
        owner == 0 && local != 0 && ownedSoloSession && !joinedRoom && lobbyId == 0 ? local : owner;
}
