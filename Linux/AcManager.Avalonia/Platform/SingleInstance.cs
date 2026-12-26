using System;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using FirstFloor.ModernUI.Helpers;

namespace AcManager.Avalonia.Platform {
    /// <summary>
    /// One Content Manager at a time, as on Windows: a second start (a double-clicked archive, an acmanager:// link
    /// from a website) passes its arguments to the running window over a Unix socket and exits.
    /// </summary>
    public static class SingleInstance {
        private static string SocketPath {
            get {
                var runtime = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR");
                if (string.IsNullOrEmpty(runtime) || !Directory.Exists(runtime)) runtime = Path.GetTempPath();
                return Path.Combine(runtime, $"actools-content-manager-{Environment.UserName}.sock");
            }
        }

        /// <summary>True if another instance took the arguments (an empty list just brings it forward).</summary>
        public static bool TrySend(string[] args) {
            if (!File.Exists(SocketPath)) return false;
            try {
                using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
                socket.Connect(new UnixDomainSocketEndPoint(SocketPath));
                var full = args.Select(x => File.Exists(x) || Directory.Exists(x) ? Path.GetFullPath(x) : x);
                socket.Send(Encoding.UTF8.GetBytes(string.Join("\n", full) + "\n"));
                socket.Shutdown(SocketShutdown.Send);
                return true;
            } catch (SocketException) {
                return false; // Left over from an instance that crashed.
            }
        }

        /// <summary>Listen for later starts; <paramref name="received"/> is called on a background thread.</summary>
        public static void Listen(Action<string[]> received) {
            try {
                if (File.Exists(SocketPath)) File.Delete(SocketPath);
                var server = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
                server.Bind(new UnixDomainSocketEndPoint(SocketPath));
                server.Listen(4);
                new Thread(() => {
                    while (true) {
                        try {
                            using var client = server.Accept();
                            using var stream = new NetworkStream(client);
                            using var reader = new StreamReader(stream, Encoding.UTF8);
                            var args = reader.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries);
                            received(args);
                        } catch (Exception e) {
                            Logging.Warning(e);
                        }
                    }
                }) { IsBackground = true, Name = "Single instance" }.Start();
                AppDomain.CurrentDomain.ProcessExit += (s, e) => {
                    try { File.Delete(SocketPath); } catch { /* ignored */ }
                };
            } catch (Exception e) {
                Logging.Warning($"Can’t listen for other starts: {e.Message}");
            }
        }
    }
}
