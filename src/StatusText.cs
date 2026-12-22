using System;

namespace Duet
{
    public sealed partial class Plugin
    {
        private static string StatusText(string message)
        {
            if (message == null) return "";
            if (message.StartsWith("Steam에서 곡 정보를 가져오지 못했습니다: ", StringComparison.Ordinal))
                return T("Steam에서 곡 정보를 가져오지 못했습니다: ", "Couldn't get level details from Steam: ", "无法从 Steam 获取关卡信息：") + message.Substring("Steam에서 곡 정보를 가져오지 못했습니다: ".Length);
            if (message.StartsWith("Steam 다운로드에 실패했습니다: ", StringComparison.Ordinal))
                return T("Steam 다운로드에 실패했습니다: ", "Steam download failed: ", "Steam 下载失败：") + message.Substring("Steam 다운로드에 실패했습니다: ".Length);
            if (message.StartsWith("곡을 불러오지 못했습니다: ", StringComparison.Ordinal))
                return T("곡을 불러오지 못했습니다: ", "Couldn't load the level: ", "无法加载关卡：") + message.Substring("곡을 불러오지 못했습니다: ".Length);

            switch (message)
            {
                case "": return "";
                case "Steam 사용자": return T("Steam 사용자", "Steam user", "Steam 用户");
                case "나: ": return T("나: ", "Me: ", "我：");
                case "방장이 방을 닫았습니다.": return T(message, "The host closed the room.", "房主已关闭房间。");
                case "방장이 방에서 내보냈습니다.": return T(message, "The host removed you from the room.", "房主已将你移出房间。");
                case "방을 만들 수 없습니다.": return T(message, "Can't create a room.", "无法创建房间。");
                case "방을 만드는 중입니다.": return T(message, "Creating room…", "正在创建房间…");
                case "먼저 방에 참가해 주세요.": return T(message, "Join a room first.", "请先加入房间。");
                case "방장만 초대할 수 있습니다.": return T(message, "Only the host can invite players.", "只有房主可以邀请玩家。");
                case "방에 참가할 수 없습니다.": return T(message, "Can't join a room.", "无法加入房间。");
                case "방 코드가 올바르지 않습니다.": return T(message, "Invalid room code.", "房间代码无效。");
                case "방에 참가하는 중입니다.": return T(message, "Joining room…", "正在加入房间…");
                case "방에서 나왔습니다.": return T(message, "Left the room.", "已离开房间。");
                case "참가자를 내보냈습니다.": return T(message, "Player removed.", "已移出玩家。");
                case "참가자에게 퇴장 요청을 보내지 못했습니다.": return T(message, "Couldn't ask the player to leave.", "无法请求该玩家离开。");
                case "방장이 나가 방 연결을 종료했습니다.": return T(message, "The host left. Room closed.", "房主已离开，房间已关闭。");
                case "방이 다시 참가할 수 있습니다.": return T(message, "The room is open again.", "房间已重新开放。");
                case "새 방으로 옮겼습니다.": return T(message, "Moved to a new room.", "已切换到新房间。");
                case "방을 만들지 못했습니다.": return T(message, "Couldn't create the room.", "无法创建房间。");
                case "방 설정에 실패했습니다.": return T(message, "Couldn't configure the room.", "无法设置房间。");
                case "방이 준비되었습니다.": return T(message, "Room is ready.", "房间已准备就绪。");
                case "방에 참가하지 못했습니다.": return T(message, "Couldn't join the room.", "无法加入房间。");
                case "지원하지 않는 방입니다.": return T(message, "This room isn't supported.", "此房间不受支持。");
                case "방에 참가했습니다.": return T(message, "Joined the room.", "已加入房间。");

                case "지원하지 않는 곡입니다.": return T(message, "This level isn't supported.", "此关卡不受支持。");
                case "곡을 불러오는 중…": return T(message, "Loading level…", "正在加载关卡…");
                case "잠금 해제되지 않았거나 사용할 수 없는 기본곡입니다.": return T(message, "This base-game level is locked or unavailable.", "此基础游戏关卡尚未解锁或不可用。");
                case "창작마당 곡 파일을 찾지 못했습니다.": return T(message, "Workshop level file not found.", "未找到创意工坊关卡文件。");
                case "Steam 창작마당을 사용할 수 없습니다.": return T(message, "Steam Workshop is unavailable.", "Steam 创意工坊不可用。");
                case "창작마당 곡 정보를 확인하는 중…": return T(message, "Checking Workshop level…", "正在检查创意工坊关卡…");
                case "창작마당 다운로드 시간이 초과되었습니다.": return T(message, "Workshop download timed out.", "创意工坊下载超时。");
                case "Steam 곡 정보 요청이 취소되었습니다.": return T(message, "Steam level lookup was canceled.", "Steam 关卡查询已取消。");
                case "Steam 창작마당에서 곡을 찾지 못했습니다.": return T(message, "Level not found on Steam Workshop.", "未在 Steam 创意工坊找到关卡。");
                case "다른 게임용 창작마당 항목은 불러올 수 없습니다.": return T(message, "This Workshop item is for another game.", "此创意工坊项目属于其他游戏。");
                case "Steam에서 창작마당 곡을 다운로드하는 중…": return T(message, "Downloading Workshop level from Steam…", "正在从 Steam 下载创意工坊关卡…");
                case "Steam 다운로드가 완료되지 않았습니다.": return T(message, "Steam download didn't finish.", "Steam 下载未完成。");
                case "Steam이 안전하지 않은 창작마당 경로를 반환했습니다.": return T(message, "Steam returned an invalid Workshop path.", "Steam 返回了无效的创意工坊路径。");
                case "다운로드는 끝났지만 곡 파일을 찾지 못했습니다.": return T(message, "Download finished, but the level file wasn't found.", "下载已完成，但未找到关卡文件。");
                case "Steam 창작마당 다운로드를 기다리는 중…": return T(message, "Waiting for Steam Workshop download…", "正在等待 Steam 创意工坊下载…");
                case "창작마당 곡 경로를 확인하지 못했습니다.": return T(message, "Couldn't locate the Workshop level.", "无法找到创意工坊关卡。");
                case "곡을 불러왔습니다.": return T(message, "Level loaded.", "关卡已加载。");

                case "Steam에서 메시지를 보낼 수 없어 연결을 종료했어요.": return T(message, "Disconnected because Steam couldn't send a message.", "Steam 无法发送消息，连接已断开。");
                case "연결을 종료했어요.": return T(message, "Disconnected.", "连接已断开。");
                case "선택한 곡을 열지 못했어요.": return T(message, "Couldn't open the selected level.", "无法打开所选关卡。");
                case "이 곡에서 지정한 연습 구간을 만들지 못했어요.": return T(message, "Couldn't set the practice section for this level.", "无法为此关卡设置练习区间。");
                case "곡 처음에서 출발할 수 없어요.": return T(message, "Couldn't start from the beginning of the level.", "无法从关卡开头开始。");
                case "체크포인트로 돌아가지 못했어요. 처음부터 시작해 주세요.": return T(message, "Couldn't return to the checkpoint. Start from the beginning.", "无法返回检查点，请从头开始。");
                case "곡을 벗어났어요.": return T(message, "You left the level.", "已离开关卡。");
                case "게임이 출발 신호를 받지 못했어요.": return T(message, "The game didn't receive the start signal.", "游戏未收到开始信号。");
                case "듀엣을 중단했어요. BepInEx 로그를 확인해 주세요.": return T(message, "Duet stopped. Check the BepInEx log.", "双人模式已停止，请查看 BepInEx 日志。");
                case "이 구간에서 실패 방지로 계속할 수 없어요.": return T(message, "Can't continue with No Fail in this section.", "此区间无法使用不失败模式继续。");
                case "상대 타일 진행이 어긋나 중단했어요.": return T(message, "Stopped because the other player's tile progress diverged.", "双方的地砖进度不一致，已停止。");

                case "친구의 응답이 없어요. 방에 다시 들어가 주세요.": return T(message, "No response from your friend. Please rejoin the room.", "好友未响应，请重新进入房间。");
                case "친구와 연결이 끊겼어요.": return T(message, "Connection to your friend was lost.", "与好友的连接已断开。");
                case "곡 준비 시간이 초과됐어요.": return T(message, "Level setup timed out.", "关卡准备超时。");
                case "두 채보나 게임 설정이 달라요.": return T(message, "The charts or game settings don't match.", "谱面或游戏设置不一致。");
                case "출발 시각을 놓쳤어요. 다시 시작해 주세요.": return T(message, "The start time was missed. Please try again.", "错过了开始时间，请重试。");
                case "친구의 완주를 확인하지 못했어요.": return T(message, "Couldn't confirm your friend's finish.", "无法确认好友已完成。");
                case "친구와 듀엣 버전이 달라요. 둘 다 최신 버전으로 설치해 주세요.": return T(message, "Your Duet versions differ. Both players need the latest version.", "双人模式版本不一致，请双方都安装最新版。");
                case "친구가 나갔어요.": return T(message, "Your friend left.", "好友已离开。");
                case "친구 쪽에서 플레이를 중단했어요.": return T(message, "Your friend stopped the session.", "好友已停止本次游玩。");
                case "출발 시간을 맞추지 못했어요.": return T(message, "Couldn't synchronize the start time.", "无法同步开始时间。");
                default: return message;
            }
        }
    }
}
