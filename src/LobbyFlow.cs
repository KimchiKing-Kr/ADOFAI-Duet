using System;
using ADOFAI;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Duet
{
    public sealed partial class Plugin
    {
        private readonly Rooms _rooms = new Rooms();
        private ulong _boundPeer;
        private bool _inRoom, _showOptions, _details, _wantedRed = true, _waitingApproval;
        private long _inputAfter, _nextStatus, _lastActivity, _nextRoster, _copiedUntil;
        private bool _guestReady;
        private string _approvedSong, _pendingSong, _code = "", _chat = "";
        private Vector3 _pointer;
        private int _adoptScene;
        private enum Page { Home, Public, Code, Legacy }
        private Page _pageMode;

        private void PollRooms()
        {
            if (_rooms.Available && (!_rooms.Active || _rooms.Busy || Now() >= _nextRoster)) _rooms.Poll();
            if (_rooms.ShowRequested && (_room != null || _owned || _rooms.Active))
                _rooms.ConsumeRequestedJoin();
            if (_rooms.ShowRequested && _rooms.Available && !_owned && !_rooms.Busy && !_rooms.Active &&
                _room == null && ADOBase.controller != null && !ADOBase.controller.gameworld)
            {
                string code = _rooms.RequestedCode;
                _rooms.ConsumeRequestedJoin();
                _rooms.Join(code);
                _open = true;
            }
            if (!_rooms.Active)
            {
                if (_inRoom)
                {
                    _inRoom = false;
                    _boundPeer = 0;
                    EndPair();
                    _pageMode = Page.Home;
                }
                return;
            }
            if (!_inRoom)
            {
                _host = _rooms.IsHost;
                _inRoom = _open = true;
                _showOptions = false;
                _nextRoster = 0;
                _message = _chat = "";
            }
            if (_leaving || Now() < _nextRoster) return;
            // Departures reach us over the link first. Leave Steam's roster alone during a song.
            _nextRoster = Now() + (_room != null && _room.Active ? 1000 : 150);
            ulong peer = _rooms.PeerId;
            if (_boundPeer != peer)
            {
                if (_boundPeer != 0) EndPair();
                _boundPeer = peer;
                if (peer != 0 && !_leaving) Connect(peer, _rooms.PeerName);
                else _boundPeer = 0;
            }
            _guestReady = _host && peer != 0 && _room != null && _rooms.PeerReady;
        }

        private void EndPair()
        {
            _room?.Close();
            _link.Disconnect();
            _room = null;
            _friend = null;
            _confirmKick = false;
            _adoptScene = 0;
            _chat = "";
            _approvedSong = _pendingSong = null;
            _waitingApproval = _showOptions = _guestReady = false;
            _open = true;
            _songs.Cancel();
            if (_owned) LeaveLevel();
        }

        private void TrackSelection(Session r)
        {
            if (!r.Host || _leaving) return;
            long now = Now();
            if (Input.anyKeyDown || Input.mousePosition != _pointer || _lastActivity == 0)
            {
                _pointer = Input.mousePosition;
                _lastActivity = now;
            }
            if (now >= _nextStatus)
            {
                _nextStatus = now + 900;
                r.ShowSelection(Selected(), (int)((now - _lastActivity) / 1000), !_open);
            }
            if (_pendingSong != null)
            {
                if (_open || Selected() != _pendingSong) _pendingSong = null;
                else if (_guestReady) BeginSelected();
            }
        }

        private void BeginSelected()
        {
            var r = _room;
            if (r == null || r.State != Phase.Lobby || !r.Host) { _open = true; return; }
            string key = Selected();
            if (key == null) { _message = T("지원하지 않는 곡", "Unsupported level", "不支持此关卡"); _open = true; return; }
            if (_rooms.Active && !_rooms.PeerReady)
            {
                _pendingSong = key;
                _open = false;
                return;
            }
            _pendingSong = null;
            ResetRange(key);
            var c = ADOBase.controller;
            // The host is already at the original start for most songs. Keep its camera, intro and scene.
            _adoptScene = !_practice && !GCS.practiceMode && !GCS.speedTrialMode && _speed == 100 &&
                c?.playerOne?.currFloor?.seqID == 0 && !c.isCutscene && !c.paused && GCS.checkpointNum == 0
                ? SceneManager.GetActiveScene().handle : 0;
            r.Offer(key, _speed, _practice, _first, _length, _noFail, file: _songs.CurrentFile());
        }

        private void ResetRange(string key)
        {
            if (key == null || key == _rangeSong) return;
            _rangeSong = key;
            _first = 1;
            _length = Math.Min(20, Math.Max(1, (ADOBase.lm?.listFloors?.Count ?? 1) - 1));
        }

        private bool AwaitConsent(Session r)
        {
            if (!_rooms.Active || r.Host) return false;
            // A Steam readiness update can lag one offer. Return to the room without loading.
            if (!_rooms.Ready) { r.Return(); return true; }
            if (_rooms.RequiresApproval && _approvedSong != r.Song && Songs.NeedsDownload(r.Song, r.File))
            {
                _waitingApproval = _open = true;
                return true;
            }
            return false;
        }
    }
}
