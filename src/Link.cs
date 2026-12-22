using System;
using System.Collections.Generic;
using System.Text;
using Steamworks;

namespace Duet
{
    // The game owns Steam initialization and callbacks. Each peer explicitly selects the other.
    internal sealed class Link : IDisposable
    {
        private const int Channel = 7;
        private readonly byte[] _buffer = new byte[1024], _out = new byte[1024];
        private ulong _selected;
        public bool Available => SteamClient.IsValid;
        public bool SendFailed { get; private set; }

        public IEnumerable<KeyValuePair<ulong, string>> Friends()
        {
            if (!Available) yield break;
            foreach (var friend in SteamFriends.GetFriends())
                if (friend.IsFriend && friend.IsOnline && !friend.IsMe)
                    yield return new KeyValuePair<ulong, string>((ulong)friend.Id, friend.Name ?? friend.Id.ToString());
        }

        public void Select(ulong id)
        {
            Disconnect();
            SendFailed = false;
            if (!Available || id == 0) return;
            _selected = id;
            SteamNetworking.OnP2PSessionRequest += AcceptSelected;
            SteamNetworking.AcceptP2PSessionWithUser((SteamId)id);
        }

        private void AcceptSelected(SteamId id)
        {
            if (_selected != 0 && (ulong)id == _selected)
                SteamNetworking.AcceptP2PSessionWithUser(id);
        }

        public void Send(string message)
        {
            if (_selected == 0 || !Available) return;
            int length = Encoding.UTF8.GetBytes(message, 0, message.Length, _out, 0);
            if (!SteamNetworking.SendP2PPacket((SteamId)_selected, _out, length, Channel, P2PSend.Reliable))
                SendFailed = true;
        }

        public void Poll(Action<string> receive)
        {
            if (_selected == 0 || !Available) return;
            for (int i = 0; i < 128 && SteamNetworking.IsP2PPacketAvailable(Channel); i++)
            {
                uint size = 0;
                SteamId sender = 0;
                if (!SteamNetworking.ReadP2PPacket(_buffer, ref size, ref sender, Channel)) break;
                if ((ulong)sender == _selected && size <= 170)
                    receive(Encoding.UTF8.GetString(_buffer, 0, (int)size));
            }
        }

        public void Disconnect()
        {
            if (_selected == 0) return;
            SteamNetworking.OnP2PSessionRequest -= AcceptSelected;
            if (Available) SteamNetworking.CloseP2PSessionWithUser((SteamId)_selected);
            _selected = 0;
        }
        public void Dispose() => Disconnect();
    }
}