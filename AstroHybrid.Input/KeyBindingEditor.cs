using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;

namespace AstroHybrid.Input
{
    public abstract class Observable : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;

        protected void Changed([CallerMemberName] string? property = null) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));

        protected void Set<T>(ref T field, T value, [CallerMemberName] string? property = null)
        {
            if (EqualityComparer<T>.Default.Equals(field, value)) return;
            field = value;
            Changed(property);
        }
    }

    /// <summary>One key box.</summary>
    public sealed class KeySlot(GameControl control, int index) : Observable
    {
        private string _text = "";
        private bool _isListening;

        public GameControl Control { get; } = control;
        public int Index { get; } = index;

        public string Text { get => _text; internal set { Set(ref _text, value); Changed(nameof(Description)); } }
        public bool IsListening { get => _isListening; internal set => Set(ref _isListening, value); }

        /// <summary>For screen readers.</summary>
        public string Description =>
            $"{Control.Group}, {Control.Label}, {(Index == 0 ? "main key" : "second key")}: {(Text == "" ? "none" : Text)}";
    }

    public sealed class KeyRow(GameControl control)
    {
        public string Label { get; } = control.Label;
        public KeySlot Main { get; } = new(control, 0);
        public KeySlot Second { get; } = new(control, 1);
    }

    public sealed class KeyGroup(string name, IReadOnlyList<KeyRow> rows)
    {
        public string Name { get; } = name;
        public IReadOnlyList<KeyRow> Rows { get; } = rows;
    }

    /// <summary>The state behind the Keyboard &amp; Mouse section of both launchers. The views only report clicks and keys.</summary>
    public sealed class KeyBindingEditor : Observable
    {
        private const string Prompt = "Press a key, or click the box with a mouse button.";

        private readonly Func<IKeyboardMouseSettings> _settings;
        private readonly Func<IReadOnlyDictionary<int, string>> _readLayout;
        private readonly Action _save;
        private readonly KeySlot[] _slots;
        private KeySlot? _listening;
        private string _hint = Prompt;
        private bool _isRefused;

        public KeyBindingEditor(Func<IKeyboardMouseSettings> settings, Func<IReadOnlyDictionary<int, string>> readLayout, Action save)
        {
            _settings = settings;
            _readLayout = readLayout;
            _save = save;
            var groups = KeyBindings.Controls.GroupBy(control => control.Group)
                .Select(group => new KeyGroup(group.Key, group.Select(control => new KeyRow(control)).ToArray())).ToArray();
            var camera = Array.FindIndex(groups, group => group.Name == "Camera");
            LeftGroups = groups.Take(camera).ToArray();
            RightGroups = groups.Skip(camera).ToArray();
            _slots = groups.SelectMany(group => group.Rows).SelectMany(row => new[] { row.Main, row.Second }).ToArray();
            Refresh();
        }

        public IReadOnlyList<KeyGroup> LeftGroups { get; }
        public IReadOnlyList<KeyGroup> RightGroups { get; }

        /// <summary>The box that waits for a key, or null.</summary>
        public KeySlot? Listening => _listening;

        /// <summary>The text next to the listening box: what to do, or why the last key was refused.</summary>
        public string Hint { get => _hint; private set => Set(ref _hint, value); }
        public bool IsRefused { get => _isRefused; private set => Set(ref _isRefused, value); }
        public bool CanClear => _listening is { } slot && KeyBindings.Effective(_settings())[slot.Control.Name][slot.Index] != null;

        public bool CanRestoreDefaults =>
            _settings() is { } settings && (settings.KeyBindings != null || settings.MouseSensitivity != null || settings.MouseInvertY || !settings.ShowKeysInPrompts);

        public double Sensitivity
        {
            get => KeyBindings.Sensitivity(_settings());
            set
            {
                var rounded = Math.Round(value, 1);
                if (rounded == Sensitivity) return;
                _settings().MouseSensitivity = rounded == KeyBindings.DefaultSensitivity ? null : rounded;
                ChoicesChanged();
                _save();
            }
        }

        public string SensitivityText => Sensitivity.ToString("0.0", CultureInfo.CurrentCulture);

        public bool InvertY
        {
            get => _settings().MouseInvertY;
            set
            {
                if (value == InvertY) return;
                _settings().MouseInvertY = value;
                ChoicesChanged();
                _save();
            }
        }

        public bool ShowKeysInPrompts
        {
            get => _settings().ShowKeysInPrompts;
            set
            {
                if (value == ShowKeysInPrompts) return;
                _settings().ShowKeysInPrompts = value;
                ChoicesChanged();
                _save();
            }
        }

        public void Listen(KeySlot slot)
        {
            Cancel();
            _listening = slot;
            slot.IsListening = true;
            slot.Text = "Press a key";
            Changed(nameof(CanClear));
        }

        /// <summary>
        /// Binds the pressed input, or shows why it cannot be bound and keeps listening. Null is a key without an SDL name.
        /// </summary>
        public void Press(string? input)
        {
            if (_listening is not { } slot) return;
            if (PhysicalKeys.Refusal(input) is { } reason)
            {
                Hint = reason + " Choose another key.";
                IsRefused = true;
                return;
            }
            Store(slot, input);
        }

        public void Clear()
        {
            if (_listening is { } slot) Store(slot, null);
        }

        public void Cancel()
        {
            if (_listening is not { } slot) return;
            slot.IsListening = false;
            _listening = null;
            Hint = Prompt;
            IsRefused = false;
            Refresh();
        }

        public void RestoreDefaults()
        {
            Cancel();
            KeyBindings.RestoreDefaults(_settings());
            Refresh();
            _save();
        }

        /// <summary>Shows the settings and the keyboard layout as they are now.</summary>
        public void Refresh()
        {
            var bindings = KeyBindings.Effective(_settings());
            var layout = _readLayout();
            foreach (var slot in _slots.Where(slot => slot != _listening))
            {
                slot.Text = bindings[slot.Control.Name][slot.Index] is { } input ? PhysicalKeys.Label(input, layout) : "";
            }
            ChoicesChanged();
        }

        private void Store(KeySlot slot, string? input)
        {
            KeyBindings.Assign(_settings(), slot.Control.Name, slot.Index, input);
            Cancel();
            _save();
        }

        private void ChoicesChanged()
        {
            Changed(nameof(Sensitivity));
            Changed(nameof(SensitivityText));
            Changed(nameof(InvertY));
            Changed(nameof(ShowKeysInPrompts));
            Changed(nameof(CanRestoreDefaults));
        }
    }
}
