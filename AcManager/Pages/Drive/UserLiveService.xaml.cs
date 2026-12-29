using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Permissions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using AcManager.Controls;
using AcManager.Controls.Helpers;
using AcManager.Controls.UserControls;
using AcManager.Controls.UserControls.Web;
using AcManager.Internal;
using AcManager.Pages.Lists;
using AcManager.Pages.Windows;
using AcManager.Tools.AcObjectsNew;
using AcManager.Tools.Data;
using AcManager.Tools.Helpers;
using AcManager.Tools.Managers;
using AcManager.Tools.Managers.Plugins;
using AcTools.Utils.Helpers;
using FirstFloor.ModernUI.Helpers;
using FirstFloor.ModernUI.Presentation;
using FirstFloor.ModernUI.Serialization;
using FirstFloor.ModernUI.Windows;
using FirstFloor.ModernUI.Windows.Navigation;

namespace AcManager.Pages.Drive {
    public partial class UserLiveService : IParametrizedUriContent, ILoadableContent {
        private string _url;

        public void OnUri(Uri uri) {
            _url = uri.GetQueryParam("url");
            var entry = SettingsHolder.Live.UserEntries.GetByIdOrDefault(uri.GetQueryParam("url"));
            if (entry?.HighlightColor != null) {
                this.SetCustomAccentColor(entry.HighlightColor.Value);
            } else {
                var color = uri.GetQueryParam("color");
                if (!string.IsNullOrEmpty(color)) {
                    this.SetCustomAccentColor(color.As(Colors.YellowGreen));
                } else {
                    Browser.PreferTransparentBackground = false;
                }
            }
            Browser.StartPage = _url;
            Browser.KeepAliveKey = "ulsk:" + _url;
            Browser.SaveKey = "ulss:" + _url;
        }

        private static PluginsRequirement _requirement;
        public static PluginsRequirement Requirement => _requirement ?? (_requirement = new PluginsRequirement(KnownPlugins.CefSharp));

        public async Task LoadAsync(CancellationToken cancellationToken) {
            await CarsManager.Instance.EnsureLoadedAsync();
            await TracksManager.Instance.EnsureLoadedAsync();
        }

        public void Load() {
            CarsManager.Instance.EnsureLoaded();
            TracksManager.Instance.EnsureLoaded();
        }

        public void Initialize() {
            DataContext = new ViewModel();
            InitializeComponent();
        }

        private ViewModel Model => (ViewModel)DataContext;

        public class ViewModel : NotifyPropertyChanged { }

        [PermissionSet(SecurityAction.Demand, Name = "FullTrust"), ComVisible(true)]
        public class UserLiveServiceApiProxy : JsGenericProxy {
            private readonly UserLiveServiceApiBridge _bridge;

            public UserLiveServiceApiProxy(UserLiveServiceApiBridge bridge) : base(bridge) {
                _bridge = bridge;
            }

            public bool _openContentList(string kind, string ids, bool select, string action) {
                var request = LiveContentListRequest.Parse(kind, ids, select, action);
                return request != null && Sync(() => _bridge.OpenList(request));
            }
        }

        public class UserLiveServiceApiBridge : JsBridgeBase {
            internal WeakReference<WebBlock> Owner { get; set; }

            private static bool CanSelect(LiveContentListRequest request, BatchAction action) {
                var removing = action == CommonBatchActions.BatchAction_Delete.Instance;
                if (removing && !SettingsHolder.Content.DeleteConfirmation) return false;
                var data = DataProvider.Instance;
                var officialTracks = request.Tracks ? data.GetKunosContentIds("tracks") : null;

                bool Eligible(AcJsonObjectNew item) {
                    return item != null && !item.Changed && item.Author != AcCommonObject.AuthorKunos && (!removing || item.Enabled);
                }

                return request.Ids.All(id => {
                    // A track may have a modded main layout. Check the root ID as well.
                    if (id.StartsWith("ks_", StringComparison.OrdinalIgnoreCase)
                            || officialTracks?.Contains(id, StringComparer.OrdinalIgnoreCase) == true
                            || data.DlcInformations.Any(x => (request.Tracks ? x.Tracks : x.Cars).Contains(id, StringComparer.OrdinalIgnoreCase))) {
                        return false;
                    }
                    if (!request.Tracks) return Eligible(CarsManager.Instance.GetById(id));
                    var track = TracksManager.Instance.GetById(id);
                    return Eligible(track) && (track.MultiLayouts == null || track.MultiLayouts.All(Eligible));
                });
            }

            internal bool OpenList(LiveContentListRequest request) {
                var window = Application.Current?.MainWindow as MainWindow;
                var tab = Tab;
                if (window == null || tab == null || Owner == null || !Owner.TryGetTarget(out var browser)
                        || request.Tracks && !InternalUtils.IsAllRight) return false;

                var source = window.CurrentSource;
                var url = tab.LoadedUrl;
                bool IsCurrent() {
                    return !tab.IsClosed && !tab.IsLoading && browser.IsVisible && browser.CurrentTab == tab && tab.LoadedUrl == url
                            && window.CurrentSource == source && window.CurrentLinkGroup?.SelectedLink?.Source == source
                            && source?.GetQueryParam("url") == browser.StartPage && LiveContentListRequest.IsSameOrigin(browser.StartPage, url)
                            && LiveContentListRequest.IsSameOrigin(url, tab.ActiveUrl) && IsHostAllowed(url);
                }
                if (!IsCurrent()) return false;

                var page = request.Tracks ? "/Pages/Lists/TracksListPage.xaml" : "/Pages/Lists/CarsListPage.xaml";
                var group = window.MenuLinkGroups.OfType<LinkGroupFilterable>()
                        .FirstOrDefault(g => g.GroupKey == "content" && g.Source?.OriginalString == page);
                if (group == null || !group.IsEnabled || !group.IsShown) return false;

                BatchAction[] actions = null;
                BatchAction action = null;
                if (request.Select) {
                    // Track lists normally have no batch panel. Offer only common file and
                    // favourite/rating actions on this temporary instance.
                    actions = request.Tracks ? CommonBatchActions.AcCommonObjectSet : CarsListPage.GetCarBatchActions().ToArray();
                    if (request.Action != null) {
                        action = actions.FirstOrDefault(x => request.MatchesAction(x.Id));
                        if (action == null) return false;
                    }
                    if (!CanSelect(request, action)) return false;
                }

                // Let the synchronous browser call return before unloading the Live page.
                window.Dispatcher.BeginInvoke(new Action(() => {
                    if (IsCurrent()) NavigateToList(window, group, request, actions, action);
                }));
                return true;
            }

            private static void NavigateToList(MainWindow window, LinkGroupFilterable group, LiveContentListRequest request,
                    BatchAction[] actions, BatchAction action) {
                group.Initialize();
                const string tag = "live-content-list";
                foreach (var old in group.Links.Where(x => x.Tag == tag).ToList()) group.Links.Remove(old);
                var destination = group.Source.AddQueryParam("Filter", request.Filter);
                if (request.Select) {
                    // Keep the action out of the URI. History and pasted links must
                    // never prepare an action on their own.
                    destination = destination.AddQueryParam("LiveView", Guid.NewGuid().ToString("N"));
                    void OnNavigated(object sender, NavigationEventArgs args) {
                        window.FrameNavigated -= OnNavigated;
                        if (args.Source != destination || !(args.Content is AcListPage list)) return;
                        window.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => {
                            if (window.CurrentSource == destination && list.IsVisible && CanSelect(request, action)) {
                                list.PrepareLiveSelection(request, actions, action);
                            }
                        }));
                    }
                    window.FrameNavigated += OnNavigated;
                }
                group.Links.Insert(group.AddAllLink ? 1 : 0, new Link {
                    Tag = tag, IsTemporary = true, Source = destination,
                    DisplayName = "Live · " + request.Ids.Count + (request.Tracks && request.Select ? " · all layouts" : "")
                });
                window.NavigateTo(destination);
            }

            public void AddAllowedHosts(string domainName) {
                AcApiHosts.Add(domainName);
                AcApiHosts.Add(@"." + domainName);
            }

            public override void PageInject(string url, Collection<string> toInject, Collection<KeyValuePair<string, string>> replacements) {
                base.PageInject(url, toInject, replacements);
                if (IsHostAllowed(url)) {
                    toInject.Add(@"<script>window.AC = window.external;
window.AC.openContentList = function(kind, ids, options) {
    if ((kind !== 'car' && kind !== 'track') || !Array.isArray(ids) || !ids.length || ids.length > 96) return false;
    if (options === undefined) options = {};
    if (!options || typeof options !== 'object' || Array.isArray(options)) return false;
    var action = options.action === undefined ? null : options.action;
    var select = options.select === undefined ? action !== null : options.select;
    if (typeof select !== 'boolean' || (action !== null && typeof action !== 'string')) return false;
    return window.AC._openContentList(kind, JSON.stringify(ids), select, action);
};
</script>");
                }
            }

            protected override JsProxyBase MakeProxy() {
                return new UserLiveServiceApiProxy(this);
            }
        }

        private void OnWebBlockLoaded(object sender, RoutedEventArgs e) {
            var browser = (WebBlock)sender;
            browser.SetJsBridge<UserLiveServiceApiBridge>(bridge => {
                bridge.Owner = new WeakReference<WebBlock>(browser);
                bridge.AddAllowedHosts(_url.GetDomainNameFromUrl());
            });
        }
    }
}