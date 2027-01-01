using System.Collections.Generic;

namespace CompletionistsCompass
{
    /// <summary>
    /// Tracks which route room the walker is trying to leave.
    /// The target advances only when the live scene actually changes.
    /// </summary>
    internal sealed class WalkMachine
    {
        private readonly List<string> _rooms;
        private int _index;
        private int _recoveries;
        private readonly int _maxRecoveries;

        public WalkMachine(IList<string> rooms, int maxRecoveries)
        {
            _rooms = new List<string>(rooms ?? new string[0]);
            _maxRecoveries = maxRecoveries < 1 ? 1 : maxRecoveries;
        }

        public int Index
        {
            get { return _index; }
        }

        public int Recoveries
        {
            get { return _recoveries; }
        }

        public bool Finished
        {
            get { return _rooms.Count == 0 || _index >= _rooms.Count - 1; }
        }

        public bool GaveUp { get; private set; }

        public string CurrentRoom
        {
            get { return _index >= 0 && _index < _rooms.Count ? _rooms[_index] : ""; }
        }

        public string NextRoom
        {
            get { return _index + 1 < _rooms.Count ? _rooms[_index + 1] : ""; }
        }

        public void Observe(string scene)
        {
            if (string.IsNullOrEmpty(scene) || _rooms.Count == 0) return;
            if (!string.IsNullOrEmpty(NextRoom) && scene == NextRoom)
            {
                _index++;
                _recoveries = 0;
                GaveUp = false;
                return;
            }
            // Stay on the room the Knight is actually in, even if the route
            // expected a later room. Never skip ahead because a timer expired.
            for (int i = 0; i < _rooms.Count; i++)
            {
                if (_rooms[i] == scene)
                {
                    if (i != _index)
                    {
                        _index = i;
                        _recoveries = 0;
                    }
                    return;
                }
            }
        }

        public bool NoteStuck()
        {
            _recoveries++;
            if (_recoveries > _maxRecoveries)
            {
                GaveUp = true;
                return false;
            }
            return true;
        }

        public void SkipToNext()
        {
            if (_index + 1 < _rooms.Count) _index++;
            _recoveries = 0;
            GaveUp = false;
        }
    }
}
