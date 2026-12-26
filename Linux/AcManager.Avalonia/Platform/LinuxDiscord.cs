using System;
using System.Diagnostics;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AcManager.Avalonia.ViewModels;
using AcManager.Avalonia.Views;
using AcManager.DiscordRpc;
using AcManager.Tools;
using AcManager.Tools.GameProperties;
using AcManager.Tools.Helpers;
using AcManager.Tools.Helpers.Api;
using AcManager.Tools.Managers;
using AcManager.Tools.SemiGui;
using AcTools.Processes;
using AcTools.Utils.Helpers;
using FirstFloor.ModernUI;
using FirstFloor.ModernUI.Helpers;
using FirstFloor.ModernUI.Windows.Converters;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace AcManager.Avalonia.Platform {
    /// <summary>
    /// Discord rich presence, as CM on Windows (App.xaml.cs, DiscordHandler, GameDiscordPresence): what you’re doing in
    /// CM and in the race, with the car and track images CM uploaded to its Discord app, and joining an online race
    /// from a friend’s invitation. CM’s AcManager.DiscordRpc talks to Discord through its Unix socket here.
    /// </summary>
    public static class LinuxDiscord {
        private const string KeyCopyPasswordToInviteLink = "Online.CopyPasswordToInviteLink"; // CM’s OnlineServer key
        private static DiscordRichPresence _pagePresence;
        private static string _pageDetails;

        public static void Initialize() {
            if (!SettingsHolder.Integrated.DiscordIntegration) return;
            if (Environment.GetEnvironmentVariable("ACTOOLS_SCREENSHOT") != null && Environment.GetEnvironmentVariable("ACTOOLS_DISCORD_IPC_DIR") == null) {
                return; // test runs leave the real Discord alone (ACTOOLS_DISCORD_IPC_DIR points them at a test socket)
            }
            try {
                DiscordConnector.OptionVerboseMode = Environment.GetEnvironmentVariable("ACTOOLS_DISCORD_VERBOSE") == "1";
                DiscordConnector.Initialize(AcManager.Tools.Platform.LinuxBootstrap.GetDiscordClientId(), new Handler());
                DiscordImage.OptionDefaultImage = "track_ks_brands_hatch";
                GameWrapper.Started += (sender, args) => args.StartProperties.SetAdditional(new GamePresence(args.StartProperties, args.Mode));
            } catch (Exception e) {
                Logging.Warning("Discord: " + e);
            }
        }

        /// <summary>
        /// What CM’s pages show while you pick a race (“Preparing to race”, and the page: Quick Drive, Online…).
        /// Null when you’re elsewhere in CM.
        /// </summary>
        public static void SetPage(string details) {
            if (DiscordConnector.Instance == null || details == _pageDetails) return;
            _pageDetails = details;
            _pagePresence?.Dispose();
            _pagePresence = details == null ? null : new DiscordRichPresence(10, "Preparing to race", details).Default();
        }

        private sealed class Handler : IDiscordHandler {
            public bool HandlesJoin => true;
            public bool HandlesSpectate => false;
            public bool HandlesJoinRequest => true;

            public void OnFirstConnectionEstablished(string appId) {
                Logging.Write("Discord: connected");
            }

            public void JoinRequest(DiscordJoinRequest request, CancellationToken cancellation, Action<DiscordJoinRequestReply> callback) {
                ActionExtension.InvokeInMainThreadAsync(() => {
                    try {
                        var reply = DiscordJoinRequestReply.Ignore;
                        var dialog = new DialogWindow("Join request", $"{request.UserName} wants to join your race. Send an invitation?");
                        dialog.AddButton("Yes", () => {
                            reply = DiscordJoinRequestReply.Yes;
                            dialog.Close();
                        }, true);
                        dialog.AddButton("No", () => {
                            reply = DiscordJoinRequestReply.No;
                            dialog.Close();
                        });
                        dialog.AddButton("Ignore", () => dialog.Close(), isCancel: true);
                        cancellation.Register(() => ActionExtension.InvokeInMainThreadAsync(() => dialog.Close()));
                        dialog.ShowModalBlocking(MainWindow.Instance);
                        if (reply != DiscordJoinRequestReply.Ignore) callback(reply);
                    } catch (Exception e) {
                        Logging.Warning(e);
                    }
                });
            }

            public void Spectate(string secret) {
                Logging.Debug(secret);
            }

            // A friend’s invitation: CM’s join secret holds the server’s address and, if the host chose so, its password.
            public void Join(string secret) {
                ActionExtension.InvokeInMainThreadAsync(() => {
                    try {
                        var j = JObject.Parse(Decrypt(secret, JoinKey));
                        var ip = (string)j["i"];
                        var port = (int)j["p"];
                        var password = (string)j["w"];
                        OnlineViewModel.Select(ip, port, password);
                        MainWindow.Instance?.ShowOnline();
                        MainWindow.Instance?.BringToFront();
                    } catch (Exception e) {
                        NonfatalError.Notify("Can’t join invitation", e);
                    }
                });
            }
        }

        #region CM’s secrets (DiscordHandler), so invitations work between Windows and Linux
        private static readonly string JoinKey = "lwtwhevd947orz3reg47f05k";
        private static readonly string MatchKey = "g00s0kc70be133klull6uo1s";

        private static void Xor(byte[] data, byte[] key) {
            int dataLength = data.Length, keyLength = key.Length;
            for (int i = 0, k = 0; i < dataLength; i++, k++) {
                if (k == keyLength) k = 0;
                data[i] ^= key[k];
            }
        }

        private static string Encrypt(string s, string key) {
            var data = Encoding.UTF8.GetBytes(s);
            Xor(data, Encoding.UTF8.GetBytes(key));
            return data.ToCutBase64();
        }

        private static string Decrypt(string s, string key) {
            var data = s.FromCutBase64();
            if (data == null) return null;
            Xor(data, Encoding.UTF8.GetBytes(key));
            return Encoding.UTF8.GetString(data);
        }

        internal static string GetJoinSecret(string ip, int port, string password) {
            return Encrypt(new JObject { ["i"] = ip, ["p"] = port, ["w"] = password }.ToString(Formatting.None), JoinKey);
        }

        internal static string GetMatchSecret(string ip, int port, string password) {
            return Encrypt(new JObject { ["i"] = ip, ["p"] = port, ["w"] = password }.ToString(Formatting.None), MatchKey);
        }

        /// <summary>For tests: a join secret made here, read back.</summary>
        internal static string RoundTripJoinSecret(string ip, int port, string password) {
            return Decrypt(GetJoinSecret(ip, port, password), JoinKey);
        }
        #endregion

        /// <summary>CM’s GameDiscordPresence: the race, with car and track, and for online races the session and a join button.</summary>
        private sealed class GamePresence : Game.GameHandler {
            private readonly DiscordRichPresence _presence;

            public override IDisposable Set(Process process) {
                var appId = process != null ? DiscordConnector.Instance?.SetAppId(process.Id) : null;
                if (appId != null) _presence.ForceUpdate();
                return new ActionAsDisposable(() => {
                    appId?.Dispose();
                    _presence?.Dispose();
                });
            }

            public GamePresence(Game.StartProperties properties, GameMode mode) {
                switch (mode) {
                    case GameMode.Replay:
                        _presence = new DiscordRichPresence(1000, "Preparing to race", "Watching replay");
                        break;
                    case GameMode.Benchmark:
                        _presence = new DiscordRichPresence(1000, "Preparing to race", "Running benchmark");
                        break;
                    default:
                        if (properties.GetAdditional<RsrMark>() != null) {
                            _presence = new DiscordRichPresence(1000, "RSR", "Hotlap");
                        } else if (properties.GetAdditional<SrsMark>() != null) {
                            _presence = new DiscordRichPresence(1000, "SRS", "In a race");
                        } else if (properties.GetAdditional<WorldSimSeriesMark>() != null) {
                            _presence = new DiscordRichPresence(1000, "WSS", "In a race");
                        } else if (properties.ModeProperties is Game.OnlineProperties online) {
                            _presence = new DiscordRichPresence(1000, "Online", "In a race");
                            WatchForOnlineDetails(online).Ignore();
                        } else if (properties.GetAdditional<SpecialEventsManager.EventProperties>()?.EventId is string challengeId) {
                            var challenge = SpecialEventsManager.Instance.GetById(challengeId);
                            _presence = new DiscordRichPresence(1000, "Driving Solo", challenge != null ? $"Challenge | {challenge.DisplayName}" : "Challenge");
                        } else {
                            _presence = new DiscordRichPresence(1000, "Driving Solo", GetSessionName(properties.ModeProperties));
                        }
                        break;
                }

                _presence.Now()
                         .Car(properties.BasicProperties?.CarId)
                         .Track(properties.BasicProperties?.TrackId, properties.BasicProperties?.TrackConfigurationId);
            }

            private async Task WatchForOnlineDetails(Game.OnlineProperties online) {
                if (online.ServerHttpPort == null) return;
                var httpPort = online.ServerHttpPort.Value;
                string joinSecret = null, matchSecret = null;
                while (_presence?.IsDisposed == false) {
                    try {
                        var data = await KunosApiProvider.GetInformationDirectAsync(online.ServerIp, httpPort);
                        var currentSession = data.SessionTypes?.ArrayElementAtOrDefault(data.Session);
                        if (currentSession > 0) _presence.Details = ((Game.SessionType)currentSession).GetDescription();
                        if (joinSecret == null) {
                            // As CM: the password goes into invitations unless turned off (the same stored option as CM’s).
                            var password = data.Password && ValuesStorage.Get(KeyCopyPasswordToInviteLink, true) ? online.Password : null;
                            joinSecret = GetJoinSecret(online.ServerIp, httpPort, password);
                            matchSecret = GetMatchSecret(online.ServerIp, httpPort, password);
                        }
                        _presence.End = DateTime.Now + TimeSpan.FromSeconds(data.TimeLeft - Math.Round(data.Timestamp / 1000d));
                        _presence.Party = new DiscordParty(data.Id) {
                            Capacity = data.Capacity,
                            Size = data.Clients,
                            JoinSecret = joinSecret,
                            MatchSecret = matchSecret,
                        };
                        _presence.ForceUpdate();
                    } catch (Exception e) {
                        Logging.Warning(e);
                    }
                    await Task.Delay(15000);
                }
            }

            private static string GetSessionName(Game.BaseModeProperties properties) {
                switch (properties) {
                    case Game.TrackdayProperties _:
                        return "Track day";
                    case Game.HotlapProperties _:
                        return "Hotlap";
                    case Game.TimeAttackProperties _:
                        return "Time attack";
                    case Game.PracticeProperties _:
                        return "Practice";
                    case Game.WeekendProperties _:
                        return "Weekend";
                    case Game.DriftProperties _:
                        return "Drift";
                    case Game.DragProperties drag:
                        return $"Drag race | {PluralizingConverter.PluralizeExt(drag.MatchesCount, "{0} run")}";
                    case Game.RaceProperties race:
                        return $"Quick race | {PluralizingConverter.PluralizeExt(race.RaceLaps, "{0} lap")}";
                    default:
                        return "Race";
                }
            }
        }
    }
}
