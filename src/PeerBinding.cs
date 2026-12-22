namespace Duet
{
    // A member can leave and return between two Steam roster reads, even with the same ID.
    internal sealed class PeerBinding
    {
        public ulong Id { get; private set; }
        private bool _left, _returned;

        public void Bind(ulong id)
        {
            Id = id;
            _left = _returned = false;
        }

        public void Left(ulong id)
        {
            if (id != Id || id == 0) return;
            _left = true;
            _returned = false;
        }

        public void Joined(ulong id)
        {
            if (id == Id && _left) _returned = true;
        }

        public bool Changed(ulong peer) => Id != peer || _returned;
    }
}
