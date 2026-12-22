using System;
using System.Diagnostics;
using BepInEx;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using ADOFAI;

namespace Duet
{
    [BepInPlugin(Id, "Duet", "0.7.0")]
    public sealed partial class Plugin : BaseUnityPlugin
    {
        private const string Id = "kr.kimchiking.adofai.duet";
        private static Plugin _self;
        private readonly Stopwatch _timer = Stopwatch.StartNew();
        private readonly Link _link = new Link();
        private readonly Songs _songs = new Songs();
        private Session _room;
        private long Now() => _timer.ElapsedMilliseconds;
        private long NowFine() => _timer.Elapsed.Ticks / 10;
        private Action<string> _receive;
        private string _message = "";
        private int _requestedRound;
        // Compared only by equality. default means none.
        private Scene _oldScene, _playScene;
        private bool _owned, _leaving, _go, _enforcedPause, _killed;
        private bool _previousAuto, _previousOldAuto, _previousNoFail;
        private float _previousPracticeSpeed;
        private int _previousPracticeLength;
        private long _canReady, _goDeadline, _closeAt, _resultsAt;
        private Phase _last;
        private Harmony _patches;

        private void Awake()
        {
            _self = this;
            _songs.BeforeLoad = Configure;
            _patches = new Harmony(Id);
            try
            {
                _patches.PatchAll(typeof(Plugin).Assembly);
                UnityEngine.Debug.Log("[Duet] This game is modded.");
                Logger.LogInfo("Duet ready (F8)");
            }
            catch (Exception e)
            {
                _patches.UnpatchSelf();
                Logger.LogError(e);
                enabled = false;
            }
        }
        private void OnDestroy()
        {
            _patches?.UnpatchSelf();
            if (_glow != null) Destroy(_glow);
            if (_orb != null) Destroy(_orb);
            _rooms.Dispose();
            _link.Dispose();
            _self = null;
        }

        private void Connect(ulong id, string friend)
        {
            _closeAt = 0;
            _link.Select(id);
            _friend = friend;
            _message = "";
            _requestedRound = 0;
            _last = Phase.Pairing;
            _room = new Session(_host, _link.Send, Now, NowFine) { PartnerMark = ReceivePartnerMark };
            _receive = _room.Receive;
            _lastActivity = Now();
        }

        private void Disconnect()
        {
            _rooms.Leave();
            _inRoom = _showOptions = _waitingApproval = false;
            _rooms.Binding.Bind(0);
            _friend = null;
            _confirmKick = _guestReady = false;
            _adoptScene = default;
            _approvedSong = _pendingSong = null;
            _pageMode = Page.Home;
            // Allow Steam to flush the reliable departure message before closing the channel.
            bool notify = _room != null && _room.Paired;
            _room?.Close();
            if (notify) _closeAt = Now() + 750;
            else _link.Disconnect();
            _room = null;
            _songs.Cancel();
            _open = true;
            if (_owned) LeaveLevel();
        }

        // A start or resume that waits for the next frame lands up to a whole frame late, and by a
        // different amount on each PC. Spend the last part of this frame waiting for the exact moment.
        private static void HoldForEdge(Session r)
        {
            long limit = (long)(Mathf.Clamp(Time.unscaledDeltaTime * 1.25f, .004f, .04f) * 1000000f);
            if (r.UntilEdge > limit) return;
            while (r.UntilEdge > 0) System.Threading.Thread.SpinWait(20);
        }

        // Packets normally wait for the next frame, which hides the true trip time. While the shared
        // countdown stands still, keep reading for part of each frame so the clocks can be matched.
        private void Listen(Session r)
        {
            if (!r.Syncing || !_link.Available) return;
            long until = NowFine() + (long)(Mathf.Clamp(Time.unscaledDeltaTime * .6f, 0f, .012f) * 1000000f);
            while (r.Syncing && NowFine() < until)
            {
                System.Threading.Thread.SpinWait(50);
                _link.Poll(_receive);
                r.Tick();
            }
        }

        // Losing the partner must not close the host's room. Steam may list them a little longer than
        // the connection lives, so wait for a roster change or a confirmed leave and rejoin.
        private void DropPeer(string reason)
        {
            if (_rooms.Active && _rooms.IsHost) EndPair();
            else Disconnect();
            _message = reason;
        }

        private void RestoreSolo()
        {
            _owned = _leaving = false;
            _go = false;
            _playScene = default;
            ResetRoundEffects();
            RDC.auto = _previousAuto;
            RDC.useOldAuto = _previousOldAuto;
            // Also covers leaving through the game's own pause menu.
            GCS.checkpointNum = 0;
            GCS.practiceMode = false;
            GCS.useNoFail = _previousNoFail;
            GCS.practiceSpeed = _previousPracticeSpeed;
            GCS.practiceLength = _previousPracticeLength;
        }

        private bool _pausedByMenu;
        private void ToggleMenu()
        {
            if (_waitingApproval) return;
            _showOptions = false;
            _inputAfter = Now() + 160;
            _open = !_open;
            if (!Live) return;
            if (_open) _pausedByMenu = !_room.Paused;
            if (_pausedByMenu) _room.Pause(_open);
        }

        private void Update()
        {
            // The layout pass only serves the menu. Skip it while playing.
            bool menu = _open || _room == null;
            if (useGUILayout != menu) useGUILayout = menu;
            try
            {
                if (_closeAt > 0 && Now() >= _closeAt)
                {
                    _closeAt = 0;
                    _link.Disconnect();
                }
                PollRooms();
                if (Input.GetKeyDown(KeyCode.F8) && _room?.State != Phase.Lost && _room?.State != Phase.Won) ToggleMenu();
                if (!_open && _room != null && _room.State == Phase.Lobby && _pendingSong != null &&
                    Input.GetKeyDown(KeyCode.Escape)) { _pendingSong = null; _open = true; }
                if (!_leaving && _room != null && _room.Host && (_room.State == Phase.Lost || _room.State == Phase.Won) &&
                    Input.GetKeyDown(KeyCode.R)) Retry(_room, true);
                if (_leaving && SceneManager.GetActiveScene() != _oldScene && ADOBase.controller != null && !ADOBase.controller.gameworld)
                {
                    RestoreSolo();
                }
                // The native pause menu can leave without going through our lobby.
                if (_owned && !_leaving && _playScene != default && SceneManager.GetActiveScene() != _playScene &&
                    ADOBase.controller != null && !ADOBase.controller.gameworld)
                {
                    RestoreSolo();
                    Disconnect();
                    _open = false;
                    return;
                }
                if (_room == null) return;
                var r = _room;
                if (_link.SendFailed)
                {
                    DropPeer("Steam에서 메시지를 보낼 수 없어 연결을 종료했어요.");
                    return;
                }
                if (_link.Available) _link.Poll(_receive);
                if (r.Paused) HoldForEdge(r);
                r.Tick();
                Listen(r);
                if (r.State == Phase.Closed)
                {
                    DropPeer(r.Error ?? "연결을 종료했어요.");
                    return;
                }
                if (_leaving) return;
                if (_open && Live && !r.Paused) _open = false;
                if (_last != r.State)
                {
                    Logger.LogInfo("Round " + r.Round + " " + r.State);
                    _last = r.State;
                    _waitingApproval = _details = _showOptions = false;
                    if (r.State == Phase.Lobby)
                    {
                        if (_owned) LeaveLevel();
                        _pendingSong = null;
                        if (_rooms.Active)
                        {
                            if (r.Host) r.ChooseColor(_wantedRed);
                            else _rooms.SetReady(false);
                        }
                    }
                    _resultsAt = 0;
                    if (r.State == Phase.Error || r.State == Phase.Lobby) _open = true;
                    if (r.State == Phase.Lost || r.State == Phase.Won)
                    {
                        _open = false;
                        _resultsAt = Now() + (r.State == Phase.Lost ? 450 : r.Practice ? 650 : 3400);
                        if (r.State == Phase.Won) ShowClear();
                    }
                    if (r.State == Phase.Loading || r.State == Phase.Countdown || r.State == Phase.Playing) _open = false;
                }
                if (_resultsAt != 0 && Now() >= _resultsAt) { _open = true; _resultsAt = 0; }
                if (r.State == Phase.Lobby) { TrackSelection(r); return; }
                if (r.State == Phase.Loading && r.Round != _requestedRound)
                {
                    if (_waitingApproval || AwaitConsent(r)) return;
                    _requestedRound = r.Round;
                    _oldScene = SceneManager.GetActiveScene();
                    _playScene = default;
                    ResetRoundEffects();
                    _go = _killed = false;
                    if (!_owned)
                    {
                        _previousNoFail = GCS.useNoFail;
                        _previousAuto = RDC.auto;
                        _previousOldAuto = RDC.useOldAuto;
                        _previousPracticeSpeed = GCS.practiceSpeed;
                        _previousPracticeLength = GCS.practiceLength;
                    }
                    _owned = true;
                    if (_adoptScene != default && _adoptScene == _oldScene && r.Host && Selected() == r.Song)
                    {
                        _playScene = _oldScene;
                        _oldScene = default;
                        _canReady = Now();
                        RDC.auto = RDC.useOldAuto = false;
                        GCS.useNoFail = r.NoFail;
                    }
                    else _songs.Request(r.Song, r.File);
                    _adoptScene = default;
                }
                if (!_owned) return;
                var c = ADOBase.controller;
                if (r.State == Phase.Loading)
                {
                    if (ADOBase.loader != null && ADOBase.audioManager != null) _songs.Poll();
                    if (_songs.Failed) { r.Abort(_songs.Status); return; }
                    Scene scene = SceneManager.GetActiveScene();
                    if (_songs.Loading || scene == _oldScene || c == null || !c.gameworld || r.Ready) return;
                    if (_playScene != scene) { _playScene = scene; _canReady = Now() + 1100; }
                    if (Now() < _canReady || c.currentState != States.Start || c.isCutscene || c.playerOne?.currFloor == null ||
                        ADOBase.lm?.listFloors == null || ADOBase.lm.listFloors.Count < 2) return;
                    if (_songs.Current() != r.Song) { r.Abort("선택한 곡을 열지 못했어요."); return; }
                    if (r.Practice && (c.playerOne.currFloor.seqID != r.PracticeFirst - 1 ||
                        r.PracticeEnd >= ADOBase.lm.listFloors.Count || !ADOBase.lm.listFloors[r.PracticeEnd].checkIsPortal))
                    {
                        r.Abort("이 곡에서 지정한 연습 구간을 만들지 못했어요.");
                        return;
                    }
                    if (!r.Practice && c.playerOne.currFloor.seqID != r.Resume)
                    {
                        r.Abort(r.Resume == 0 ? "곡 처음에서 출발할 수 없어요." : "체크포인트로 돌아가지 못했어요. 처음부터 시작해 주세요.");
                        return;
                    }
                    c.noFail = r.NoFail;
                    // The portal now exists. Music scheduling counts forward from the pivot.
                    if (r.Practice) GCS.practiceLength = r.PracticeLength;
                    ReportChart(r);
                    _goDeadline = Now() + 12000;
                    return;
                }
                if (r.Busy && (_playScene != SceneManager.GetActiveScene() || c == null || !c.gameworld))
                {
                    r.Abort("곡을 벗어났어요.");
                    return;
                }
                if (r.State == Phase.Countdown) _goDeadline = r.StartAt + 8000;
                if (r.State == Phase.Playing)
                {
                    RDC.auto = false;
                    if (Live && c.currentState == States.PlayerControl && !c.paused) WatchTurn(c.playerOne);
                    if (!_go && Now() > _goDeadline) { r.Abort("게임이 출발 신호를 받지 못했어요."); return; }
                    if (c.currentState == States.Fail || c.currentState == States.Fail2) Fail();
                    // The shared stop time already runs, so the countdown has to stop as well.
                    if (c.paused != r.Paused && (c.paused || c.currentState == States.PlayerControl || c.currentState == States.Countdown))
                    {
                        _enforcedPause = true;
                        try { c.TogglePauseGame(); } finally { _enforcedPause = false; }
                    }
                }
                if (r.State == Phase.Lost && !_killed && !r.LocalFinish && c != null && c.currentState == States.PlayerControl)
                {
                    _killed = true;
                    c.playerOne.Die(false, false, null, false);
                }
            }
            catch (Exception e)
            {
                Logger.LogError(e);
                _message = "듀엣을 중단했어요. BepInEx 로그를 확인해 주세요.";
                if (_room != null && _room.Busy) _room.Abort(_message);
                else if (_room != null) Disconnect();
            }
        }

        private void Configure()
        {
            Time.timeScale = 1f;
            AudioListener.pause = false;
            scrPlayerManager.SetPlayerCount(1);
            RDC.auto = RDC.useOldAuto = false;
            GCS.speedTrialMode = _room.Speed != 100;
            GCS.nextSpeedRun = GCS.currentSpeedTrial = GCS.speedTrialMode ? _room.Speed / 100f : 1f;
            GCS.useNoFail = _room.NoFail;
            GCS.practiceMode = _room.Practice;
            if (_room.Practice)
            {
                GCS.practiceSpeed = _room.Speed / 100f;
                // In a fresh scene the game builds the portal relative to floor zero.
                // WaitForStartCo applies the chosen pivot after the portal has been created.
                GCS.practiceLength = _room.PracticeEnd;
            }
        }

        private void LeaveLevel()
        {
            _songs.Cancel();
            if (_leaving) return;
            _leaving = true;
            _oldScene = SceneManager.GetActiveScene();
            Time.timeScale = 1f;
            AudioListener.pause = false;
            GCS.customLevelPaths = null;
            GCS.customLevelId = GCS.internalLevelName = null;
            GCS.checkpointNum = 0;
            GCS.speedTrialMode = GCS.useNoFail = GCS.practiceMode = false;
            GCS.nextSpeedRun = GCS.currentSpeedTrial = 1f;
            if (ADOBase.controller != null) ADOBase.controller.exitingToMainMenu = true;
            GCS.sceneToLoad = GCNS.sceneLevelSelect;
            ADOBase.loader.LoadSceneWithTransition(WipeDirection.StartsFromRight);
        }

        // Exclude the machine's absolute audio offset. Compare relative chart timing, topology and rules.
        private static void ReportChart(Session room)
        {
            var chart = new ChartSignature();
            foreach (var f in ADOBase.lm.listFloors)
                chart.Add(f.entryTime, f.midSpin, f.auto, f.holdLength, f.numPlanets);
            string Signature(bool extended) => chart.Describe((int)GCS.difficulty, (int)GCS.hitMarginLimit, extended);
            room.Loaded(Signature(false), Signature(true));
        }
        private void Fail()
        {
            var p = ADOBase.controller?.playerOne;
            if (_room?.State != Phase.Playing || p?.currFloor == null || _killed) return;
            if (_room.NoFail)
            {
                _room.Abort("이 구간에서 실패 방지로 계속할 수 없어요.");
                return;
            }
            _killed = true;
            if (Mine(p)) _room.Miss(p.currFloor.seqID + 1);
            else _room.Abort("상대 타일 진행이 어긋나 중단했어요.");
        }
    }
}
