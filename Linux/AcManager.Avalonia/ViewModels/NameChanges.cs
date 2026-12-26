using System;
using System.Collections.Generic;
using System.ComponentModel;
using AcManager.Tools.AcObjectsNew;

namespace AcManager.Avalonia.ViewModels {
    /// <summary>
    /// Tells a sorted list that one of its items got another name (edited, or its files arrived after its folder did),
    /// so it can be put in its new place.
    /// </summary>
    public sealed class NameChanges {
        private readonly Action _changed;
        private readonly HashSet<AcObjectNew> _items = new HashSet<AcObjectNew>();

        public NameChanges(Action changed) {
            _changed = changed;
        }

        /// <summary>Follows these items instead of the ones before.</summary>
        public void Follow(IEnumerable<AcObjectNew> items) {
            var wanted = new HashSet<AcObjectNew>(items);
            foreach (var item in _items) {
                if (!wanted.Contains(item)) item.PropertyChanged -= OnPropertyChanged;
            }
            foreach (var item in wanted) {
                if (!_items.Contains(item)) item.PropertyChanged += OnPropertyChanged;
            }
            _items.Clear();
            _items.UnionWith(wanted);
        }

        private void OnPropertyChanged(object sender, PropertyChangedEventArgs e) {
            if (e.PropertyName == nameof(AcObjectNew.DisplayName)) _changed();
        }
    }
}
