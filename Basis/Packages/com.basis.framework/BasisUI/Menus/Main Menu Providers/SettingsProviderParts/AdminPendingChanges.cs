using System;
using System.Collections.Generic;

namespace Basis.BasisUI
{
    /// <summary>One value of the server's configuration, held as text that keeps every digit.</summary>
    internal sealed class AdminField
    {
        public string Key;
        public Func<string> Title;
        /// <summary>The permission the server asks for before it takes a change.</summary>
        public string Node;
        /// <summary>The request the value travels in. Values that travel together are sent together.</summary>
        public string Request;
        /// <summary>The value the server has, null while it is not known.</summary>
        public Func<string> Server;
        public Func<string, string> Format = value => value;
        /// <summary>Whether a value set here is the one the server has, for a control that shows fewer digits than there are.</summary>
        public Func<string, string, bool> Same = (a, b) => string.Equals(a ?? string.Empty, b ?? string.Empty, StringComparison.Ordinal);
        /// <summary>The switch this value belongs to. While that is off the value means nothing.</summary>
        public AdminField Switch;

        public const string On = "1", Off = "0";
    }

    /// <summary>
    /// The changes made on the Admin page that the server does not have yet. They live outside the page, so they outlast it,
    /// and a value the server sends never replaces one that waits here.
    /// </summary>
    internal sealed class AdminPendingChanges
    {
        /// <summary>How long the server has to answer with the new value before a change counts as not taken.</summary>
        public const float AnswerSeconds = 5f;

        public sealed class Change
        {
            public AdminField Field;
            public string Value;
            /// <summary>What the server had when the change was made.</summary>
            public string Before;
            public bool Sent;
            public float SentAt;

            public bool ChangedOnServer => !Field.Same(Field.Server(), Before);
        }

        private readonly List<Change> _changes = new();
        private readonly Func<float> _now;
        private readonly Action<string, Func<AdminField, string>> _send;

        public AdminPendingChanges(Action<string, Func<AdminField, string>> send, Func<float> now)
        {
            _send = send;
            _now = now;
        }

        /// <summary>Something here or on the server changed: whatever shows it is out of date.</summary>
        public event Action Changed;

        /// <summary>The server did not take these.</summary>
        public event Action<List<Change>> NotTaken;

        public IReadOnlyList<Change> All => _changes;
        public bool AnySent => _changes.Exists(change => change.Sent);
        public int WaitingCount => _changes.FindAll(change => !change.Sent).Count;
        public List<Change> Waiting() => _changes.FindAll(change => !change.Sent);

        public Change Find(AdminField field) => _changes.Find(change => change.Field == field);

        /// <summary>The value to show: the change if there is one, else what the server has.</summary>
        public string Value(AdminField field)
        {
            Change change = Find(field);
            return change != null ? change.Value : field.Server();
        }

        public void Set(AdminField field, string value)
        {
            string server = field.Server();
            Change change = Find(field);
            if (field.Same(value, server))
            {
                _changes.Remove(change);
            }
            else if (change == null)
            {
                _changes.Add(new Change { Field = field, Value = value, Before = server });
            }
            else
            {
                change.Value = value;
                change.Sent = false;
            }
            DropUnused();
            Changed?.Invoke();
        }

        private void DropUnused()
        {
            _changes.RemoveAll(change => change.Field.Switch != null && Value(change.Field.Switch) != AdminField.On);
        }

        /// <summary>The server sent something. What it now has as wanted is done.</summary>
        public void Refresh()
        {
            _changes.RemoveAll(change => change.Field.Same(change.Value, change.Field.Server()));
            DropUnused();
            Changed?.Invoke();
        }

        /// <summary>Sends every waiting change. Values nobody touched go along exactly as the server has them.</summary>
        public void Save()
        {
            List<string> requests = new();
            foreach (Change change in _changes)
            {
                if (change.Sent)
                {
                    continue;
                }
                change.Sent = true;
                change.SentAt = _now();
                if (!requests.Contains(change.Field.Request))
                {
                    requests.Add(change.Field.Request);
                }
            }
            foreach (string request in requests)
            {
                _send(request, Value);
            }
            Changed?.Invoke();
        }

        public void Undo()
        {
            _changes.RemoveAll(change => !change.Sent);
            Changed?.Invoke();
        }

        /// <summary>Takes back what the server has not answered in time.</summary>
        public void CheckAnswers()
        {
            float now = _now();
            Return(change => now - change.SentAt >= AnswerSeconds);
        }

        /// <summary>The server refused whatever needs this permission.</summary>
        public void Refuse(string node) => Return(change => change.Field.Node == node);

        private void Return(Predicate<Change> match)
        {
            List<Change> returned = _changes.FindAll(change => change.Sent && match(change));
            if (returned.Count == 0)
            {
                return;
            }
            foreach (Change change in returned)
            {
                change.Sent = false;
                change.Before = change.Field.Server();
            }
            NotTaken?.Invoke(returned);
            Changed?.Invoke();
        }

        /// <summary>Drops what can no longer be saved and gives back what that was.</summary>
        public List<Change> Drop(Predicate<Change> match)
        {
            List<Change> dropped = _changes.FindAll(match);
            if (dropped.Count > 0)
            {
                _changes.RemoveAll(match);
                Changed?.Invoke();
            }
            return dropped;
        }

        // ---- The question asked on the way out ----

        public const int MostRows = 5;

        /// <summary>The names and values the question lists, and how many more there are.</summary>
        public static List<(string Title, string Value)> Describe(IReadOnlyList<Change> changes, Func<string, string, string> fromTo, Func<string, string> meanwhile, out int more)
        {
            List<(string, string)> rows = new();
            for (int index = 0; index < changes.Count && index < MostRows; index++)
            {
                Change change = changes[index];
                string text = fromTo(Shown(change.Field, change.Before), Shown(change.Field, change.Value));
                if (change.ChangedOnServer)
                {
                    text += "\n" + meanwhile(Shown(change.Field, change.Field.Server()));
                }
                rows.Add((change.Field.Title(), text));
            }
            more = Math.Max(0, changes.Count - MostRows);
            return rows;
        }

        private const int LongestValue = 60;

        /// <summary>A value on one line, short enough for a list.</summary>
        public static string Shown(AdminField field, string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return "-";
            }
            string text = field.Format(value).Replace('\n', ' ').Replace('\r', ' ');
            return text.Length <= LongestValue ? text : text.Substring(0, LongestValue - 3) + "...";
        }
    }

    /// <summary>When the question about unsaved changes is due. Knows nothing of the menu it is asked in.</summary>
    internal struct AdminLeaveWatch
    {
        /// <summary>A prompt can take the page away and put it back within a few frames.</summary>
        public const int GraceFrames = 3;

        private bool _left, _firstThing, _untilNextOpening;
        private int _frames;

        /// <summary>Whether there is still something to look out for.</summary>
        public bool Active => _left;

        public void PageLeft()
        {
            if (!_left)
            {
                _left = true;
                _frames = 0;
            }
        }

        /// <summary>The question was taken away unanswered. It comes again when the menu is next opened.</summary>
        public void Dismissed()
        {
            _left = _untilNextOpening = true;
            _frames = 0;
        }

        /// <summary>A new menu: the question comes first there, even over the Admin page.</summary>
        public void MenuOpened()
        {
            if (_untilNextOpening)
            {
                _untilNextOpening = false;
                _firstThing = true;
                _frames = 0;
            }
        }

        public void Answered() => this = default;

        /// <summary>Called every frame while <see cref="Active"/>. True when the question is to be asked now.</summary>
        public bool Tick(bool anythingWaits, bool pageShown, bool menuOpen, bool menuBusy)
        {
            if (!anythingWaits || (pageShown && !_firstThing))
            {
                this = default;
                return false;
            }
            if (!menuOpen)
            {
                Dismissed();
                return false;
            }
            if (menuBusy || _untilNextOpening)
            {
                _frames = 0;
                return false;
            }
            return ++_frames >= GraceFrames;
        }
    }
}
