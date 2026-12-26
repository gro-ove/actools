using System.Collections;
using System.Runtime.CompilerServices;

namespace System.Windows.Data {
    /// <summary>One shared default view per collection, like WPF.</summary>
    public static class CollectionViewSource {
        private static readonly ConditionalWeakTable<object, ListCollectionView> Views = new ConditionalWeakTable<object, ListCollectionView>();

        public static ComponentModel.ICollectionView GetDefaultView(object source) {
            if (source is not IList list) return null;
            return Views.GetValue(source, s => new ListCollectionView((IList)s));
        }
    }
}
