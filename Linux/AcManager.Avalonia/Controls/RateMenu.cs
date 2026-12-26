using System;
using AcManager.Tools.AcObjectsNew;
using Avalonia.Automation;
using Avalonia.Controls;

namespace AcManager.Avalonia.Controls {
    /// <summary>
    /// Right-click menu for list items: favourite and a 1–5 star rating, kept in CM’s Ratings.data as everywhere else
    /// (the same marks as the RatingBar on the details, and what “Filter by → Ratings &amp; favourites” filters on).
    /// Shift+F10 or the Menu key opens it from the keyboard.
    /// </summary>
    public static class RateMenu {
        public static void Attach(ListBox list) {
            list.ContainerPrepared += (s, e) => {
                if (e.Container is Control container && container.ContextMenu == null) {
                    var menu = new ContextMenu();
                    menu.Opening += (o, a) => Fill(menu, container.DataContext as AcObjectNew);
                    container.ContextRequested += (o, a) => Fill(menu, container.DataContext as AcObjectNew); // right-click, Menu key
                    container.ContextMenu = menu;
                }
            };
        }

        internal static void Fill(ContextMenu menu, AcObjectNew target) {
            menu.Items.Clear();
            if (target == null) return;

            var favourite = new MenuItem {
                Header = target.IsFavourite ? "Remove from favourites" : "Add to favourites",
                ToggleType = MenuItemToggleType.CheckBox,
                IsChecked = target.IsFavourite
            };
            favourite.Click += (s, e) => target.IsFavourite = !target.IsFavourite;
            menu.Items.Add(favourite);
            menu.Items.Add(new Separator());

            for (var i = 5; i >= 1; i--) {
                var value = i;
                var item = new MenuItem {
                    Header = new string('★', value) + new string('☆', 5 - value),
                    ToggleType = MenuItemToggleType.Radio,
                    IsChecked = target.Rating.HasValue && Math.Abs(target.Rating.Value - value) < 0.5,
                    GroupName = "rating"
                };
                AutomationProperties.SetName(item, $"Rate {value} of 5");
                item.Click += (s, e) => target.Rating = value;
                menu.Items.Add(item);
            }

            var clear = new MenuItem { Header = "No rating", IsEnabled = target.Rating.HasValue };
            clear.Click += (s, e) => target.Rating = null;
            menu.Items.Add(clear);
        }
    }
}
