using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Steamworks;
using Steamworks.Data;

namespace Duet
{
    internal sealed class RoomMember
    {
        public readonly ulong Id;
        public readonly string Name;
        public readonly bool IsHost, Ready;
        public RoomMember(ulong id, string name, bool isHost, bool ready)
        { Id = id; Name = name ?? "Steam 사용자"; IsHost = isHost; Ready = ready; }
    }

    internal sealed class RoomListing
    {
        public readonly string Code, HostName;
        public readonly int Members, Capacity;
        public RoomListing(string code, string hostName, int members, int capacity)
        { Code = code; HostName = hostName ?? "Steam 사용자"; Members = members; Capacity = capacity; }
    }

    /// <summary>Two-member Steam lobby. The game's initialized Steam client owns callbacks.</summary>
    internal sealed class Rooms : IDisposable
    {
        private const string Version = "1";
        private const string VersionKey = "duet_version";
        private const string ReadyKey = "duet_ready";
        private const string RoomKey = "duet_room";
        private const string RoomValue = "1";
        private const string KickPrefix = "DUET-KICK-1:";
        private const string HostExitMessage = "DUET-HOST-EXIT-1";
        private Lobby? _lobby;
        private Task<Lobby?> _createTask, _joinTask;
        private Task<Lobby[]> _listTask;
        private bool _createPublic, _disposed, _ready;
        private int _epoch, _createEpoch, _joinEpoch, _listEpoch;
        private ulong _kickedPeer, _originalOwner;
        private readonly HashSet<ulong> _removed = new HashSet<ulong>();
        private float _kickDeadline;
        private bool _kickRoomPublic;
        private string _requestedCode;
        private bool _wasKicked;
        private readonly List<string> _chat = new List<string>();
        private readonly List<RoomListing> _listings = new List<RoomListing>();

        public bool Available => SteamClient.IsValid;
        public bool Active => _lobby.HasValue;
        public bool Busy => _createTask != null || _joinTask != null || _listTask != null;
        public bool IsHost => Active && _lobby.Value.IsOwnedBy(SteamClient.SteamId);
        public bool IsPublic => Active && _lobby.Value.GetData("duet_public") == "1";
        public bool RequiresApproval => Active && !IsHost && (IsPublic || !_lobby.Value.Owner.IsFriend);
        public string RoomCode => Active ? Duet.RoomCode.Format((ulong)_lobby.Value.Id) : "";
        public readonly PeerBinding Binding = new PeerBinding();
        // The lobby screen asks several times per frame. Read the member list from Steam once.
        private int _peerFrame = -1;
        private Friend? _peer;
        private Friend? Peer
        {
            get
            {
                if (!Active) return null;
                if (_peerFrame == UnityEngine.Time.frameCount) return _peer;
                _peerFrame = UnityEngine.Time.frameCount;
                _peer = null;
                foreach (Friend m in _lobby.Value.Members)
                    if ((ulong)m.Id != (ulong)SteamClient.SteamId && !_removed.Contains((ulong)m.Id)) { _peer = m; break; }
                return _peer;
            }
        }
        public ulong PeerId => Peer is Friend m ? (ulong)m.Id : 0;
        public string PeerName => Peer is Friend m ? m.Name ?? "" : "";
        public bool Ready => _ready;
        public bool PeerReady => Peer is Friend m && _lobby.Value.GetMemberData(m, ReadyKey) == "1";
        public bool ShowRequested => !string.IsNullOrEmpty(_requestedCode);
        public string RequestedCode => _requestedCode ?? "";
        public bool WasKicked => _wasKicked;
        public string Status { get; private set; } = "";
        public IReadOnlyList<string> ChatHistory => _chat;
        public IReadOnlyList<RoomListing> PublicRooms => _listings;
        public IReadOnlyList<RoomMember> Members
        {
            get
            {
                if (!Active) return Array.Empty<RoomMember>();
                Lobby lobby = _lobby.Value;
                return lobby.Members.Select(m => new RoomMember((ulong)m.Id, m.Name,
                    (ulong)m.Id == (ulong)lobby.Owner.Id, lobby.GetMemberData(m, ReadyKey) == "1")).ToArray();
            }
        }

        public Rooms()
        {
            SteamFriends.OnGameLobbyJoinRequested += OnJoinRequested;
            SteamMatchmaking.OnChatMessage += OnChatMessage;
            SteamMatchmaking.OnLobbyMemberLeave += OnMemberLeft;
            SteamMatchmaking.OnLobbyMemberDisconnected += OnMemberLeft;
            SteamMatchmaking.OnLobbyMemberJoined += OnMemberJoined;
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < args.Length; i++)
                if (string.Equals(args[i], "+connect_lobby", StringComparison.OrdinalIgnoreCase) && Duet.RoomCode.TryParse(args[i + 1], out ulong id))
                    _requestedCode = Duet.RoomCode.Format(id);
        }

        private void OnJoinRequested(Lobby lobby, SteamId friend)
        {
            if (!Active && !Busy) _requestedCode = Duet.RoomCode.Format((ulong)lobby.Id);
        }
        // Keep the change until PollRooms can act. Leaving a level can span many callbacks.
        private void OnMemberLeft(Lobby lobby, Friend member)
        {
            if (!Active || lobby.Id != _lobby.Value.Id) return;
            _peerFrame = -1;
            Binding.Left((ulong)member.Id);
        }
        private void OnMemberJoined(Lobby lobby, Friend member)
        {
            if (!Active || lobby.Id != _lobby.Value.Id) return;
            _peerFrame = -1;
            Binding.Joined((ulong)member.Id);
        }
        private void OnChatMessage(Lobby lobby, Friend sender, string message)
        {
            if (!Active || lobby.Id != _lobby.Value.Id || string.IsNullOrWhiteSpace(message)) return;
            if (message == HostExitMessage && (ulong)sender.Id == (ulong)lobby.Owner.Id && !IsHost)
            { Leave(); Status = "방장이 방을 닫았습니다."; return; }
            if (message == KickPrefix + (ulong)SteamClient.SteamId && (ulong)sender.Id == (ulong)lobby.Owner.Id && !IsHost)
            { _wasKicked = true; Leave(); Status = "방장이 방에서 내보냈습니다."; return; }
            if (message.StartsWith("DUET-", StringComparison.Ordinal)) return;
            if ((ulong)sender.Id == (ulong)SteamClient.SteamId) return;
            if ((ulong)sender.Id != PeerId) return;
            AddChat(sender.Name + ": " + Clean(message));
        }
        private static string Clean(string text) =>
            new string(text.Trim().Where(c => !char.IsControl(c)).Take(300).ToArray());
        private void AddChat(string message)
        { _chat.Add(message); if (_chat.Count > 100) _chat.RemoveAt(0); }
        public bool ConsumeRequestedJoin()
        { if (!ShowRequested) return false; _requestedCode = null; return true; }

        public void Create(bool open)
        {
            if (!Available || Active || Busy) { Status = "방을 만들 수 없습니다."; return; }
            _createPublic = open; _createEpoch = _epoch; Status = "방을 만드는 중입니다."; _createTask = SteamMatchmaking.CreateLobbyAsync(2);
        }
        public void Invite()
        {
            if (!Active) { Status = "먼저 방에 참가해 주세요."; return; }
            if (!IsHost) { Status = "방장만 초대할 수 있습니다."; return; }
            SteamFriends.OpenGameInviteOverlay(_lobby.Value.Id);
        }
        public void Join(string code)
        {
            if (!Available || Active || Busy) { Status = "방에 참가할 수 없습니다."; return; }
            if (!Duet.RoomCode.TryParse(code, out ulong id)) { Status = "방 코드가 올바르지 않습니다."; return; }
            _joinEpoch = _epoch; Status = "방에 참가하는 중입니다."; _joinTask = SteamMatchmaking.JoinLobbyAsync((SteamId)id);
        }
        public void Refresh()
        {
            if (!Available || Busy) return;
            _listings.Clear();
            _listEpoch = _epoch;
            _listTask = SteamMatchmaking.LobbyList.WithKeyValue(RoomKey, RoomValue).WithKeyValue(VersionKey, Version)
                .WithSlotsAvailable(1).WithMaxResults(50).RequestAsync();
        }
        public void Leave() => Exit(false);
        private void Exit(bool replacing)
        {
            _epoch++;
            _peerFrame = -1;
            if (!replacing) _removed.Clear();
            _requestedCode = null;
            if (!Active) return;
            Lobby lobby = _lobby.Value;
            if (IsHost) { lobby.SendChatString(HostExitMessage); lobby.SetJoinable(false); }
            lobby.Leave();
            _lobby = null; _ready = false; _kickedPeer = 0; _chat.Clear(); Status = "방에서 나왔습니다.";
        }
        public void Kick()
        {
            ulong id = PeerId;
            if (IsHost && id != 0) RemovePeer(id);
        }
        private void RemovePeer(ulong id)
        {
            Lobby lobby = _lobby.Value;
            _removed.Add(id);
            _peerFrame = -1;
            _kickedPeer = id;
            _kickRoomPublic = IsPublic;
            _kickDeadline = UnityEngine.Time.realtimeSinceStartup + 2f;
            lobby.SetJoinable(false);
            if (lobby.SendChatString(KickPrefix + _kickedPeer)) Status = "참가자를 내보냈습니다.";
            else Status = "참가자에게 퇴장 요청을 보내지 못했습니다.";
        }
        public void SetReady(bool ready)
        { if (!Active) return; _ready = ready; _lobby.Value.SetMemberData(ReadyKey, ready ? "1" : "0"); }
        public void SendChat(string text)
        {
            if (!Active || string.IsNullOrWhiteSpace(text)) return;
            string message = Clean(text);
            if (_lobby.Value.SendChatString(message)) AddChat("나: " + message);
        }

        public void Poll()
        {
            if (_disposed) return;
            if (Active && (ulong)_lobby.Value.Owner.Id != _originalOwner)
            { Leave(); Status = "방장이 나가 방 연결을 종료했습니다."; }
            if (Active && IsHost && _kickedPeer == 0 && _removed.Count > 0)
            {
                ulong rejoined = _lobby.Value.Members.Select(m => (ulong)m.Id).FirstOrDefault(_removed.Contains);
                if (rejoined != 0) RemovePeer(rejoined);
            }
            if (Active && IsHost && _kickedPeer != 0)
            {
                bool stillThere = _lobby.Value.Members.Any(m => (ulong)m.Id == _kickedPeer);
                if (!stillThere)
                {
                    _lobby.Value.SetJoinable(true); _kickedPeer = 0; _kickDeadline = 0;
                    Status = "방이 다시 참가할 수 있습니다.";
                }
                else if (UnityEngine.Time.realtimeSinceStartup >= _kickDeadline)
                {
                    bool reopen = _kickRoomPublic;
                    Exit(true); Create(reopen);
                }
            }
            if (_createTask != null && _createTask.IsCompleted)
            {
                Lobby? result = _createTask.IsFaulted || _createTask.IsCanceled ? null : _createTask.Result; _createTask = null;
                if (_createEpoch != _epoch) { if (result.HasValue) result.Value.Leave(); return; }
                if (!result.HasValue) { Status = "방을 만들지 못했습니다."; return; }
                Lobby lobby = result.Value; lobby.MaxMembers = 2;
                bool configured = _createPublic ? lobby.SetPublic() : lobby.SetFriendsOnly();
                configured &= lobby.SetJoinable(true) && lobby.SetData(RoomKey, RoomValue) && lobby.SetData(VersionKey, Version) && lobby.SetData("duet_public", _createPublic ? "1" : "0") && lobby.SetData("duet_host", ((ulong)SteamClient.SteamId).ToString(System.Globalization.CultureInfo.InvariantCulture)) && lobby.SetData("duet_host_name", SteamClient.Name ?? "Steam 사용자");
                if (!configured) { lobby.Leave(); Status = "방 설정에 실패했습니다."; return; }
                _lobby = lobby; _peerFrame = -1; _originalOwner = (ulong)lobby.Owner.Id; _ready = false; Status = "방이 준비되었습니다.";
            }
            if (_joinTask != null && _joinTask.IsCompleted)
            {
                Lobby? result = _joinTask.IsFaulted || _joinTask.IsCanceled ? null : _joinTask.Result; _joinTask = null;
                if (_joinEpoch != _epoch) { if (result.HasValue) result.Value.Leave(); return; }
                if (!result.HasValue) { Status = "방에 참가하지 못했습니다."; return; }
                Lobby lobby = result.Value;
                if (lobby.GetData(RoomKey) != RoomValue || lobby.GetData(VersionKey) != Version || lobby.MaxMembers != 2 || lobby.MemberCount < 1 || lobby.MemberCount > 2 || (ulong)lobby.Owner.Id == 0 || lobby.GetData("duet_host") != ((ulong)lobby.Owner.Id).ToString(System.Globalization.CultureInfo.InvariantCulture))
                { lobby.Leave(); Status = "지원하지 않는 방입니다."; return; }
                _lobby = lobby; _peerFrame = -1; _originalOwner = (ulong)lobby.Owner.Id; _ready = false; Status = "방에 참가했습니다.";
            }
            if (_listTask != null && _listTask.IsCompleted)
            {
                // Facepunch also returns null for a successful search with zero matches.
                var search = _listTask;
                _listTask = null;
                if (_listEpoch != _epoch) return;
                Lobby[] result = search.IsFaulted || search.IsCanceled ? Array.Empty<Lobby>() : search.Result ?? Array.Empty<Lobby>();
                foreach (Lobby lobby in result)
                    if (lobby.GetData(RoomKey) == RoomValue && lobby.GetData(VersionKey) == Version &&
                        lobby.GetData("duet_public") == "1" && lobby.MemberCount == 1 && lobby.MaxMembers == 2 &&
                        ulong.TryParse(lobby.GetData("duet_host"), out ulong owner) && owner != 0)
                        _listings.Add(new RoomListing(Duet.RoomCode.Format((ulong)lobby.Id),
                            Clean(lobby.GetData("duet_host_name") ?? ""), lobby.MemberCount, lobby.MaxMembers));
            }
        }
        public void Dispose()
        {
            if (_disposed) return; _disposed = true;
            SteamFriends.OnGameLobbyJoinRequested -= OnJoinRequested;
            SteamMatchmaking.OnChatMessage -= OnChatMessage;
            SteamMatchmaking.OnLobbyMemberLeave -= OnMemberLeft;
            SteamMatchmaking.OnLobbyMemberDisconnected -= OnMemberLeft;
            SteamMatchmaking.OnLobbyMemberJoined -= OnMemberJoined;
            Leave();
        }
    }
}
