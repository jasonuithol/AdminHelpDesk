using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace AdminCheats
{
    public static class Helpers
    {
        private static FieldInfo _commandsField;
        private static MethodInfo _updateCommandListMethod;

        public static Dictionary<string, Terminal.ConsoleCommand> GetCommands()
        {
            if (_commandsField == null)
                _commandsField = typeof(Terminal).GetField("commands", BindingFlags.Static | BindingFlags.NonPublic);
            return (Dictionary<string, Terminal.ConsoleCommand>)_commandsField.GetValue(null);
        }

        public static void UpdateCommandList(Terminal terminal)
        {
            if (_updateCommandListMethod == null)
                _updateCommandListMethod = typeof(Terminal).GetMethod("updateCommandList", BindingFlags.Instance | BindingFlags.NonPublic);
            _updateCommandListMethod.Invoke(terminal, null);
        }
    }

    public static class Overrides
    {
        public static bool Cheats = false;
        public static bool Server = false;
        public static bool Network = false;
        public static bool Secret = false;

        public const string green = "#aaffaa";
        public const string red = "#ff6666";
        public const string yellow = "#ffff88";

        public static bool EffectiveCheats(bool real) => Cheats || real;
        public static bool EffectiveServer(bool real) => Server || real;
        public static bool EffectiveNetwork(bool real) => Network || real;
        public static bool EffectiveSecret(bool real) => Secret || real;

        public static string FormatFlag(string name, bool real, bool overridden)
        {
            if (overridden && !real)
                return $"<color={yellow}>{name}=OVERRIDE</color>";
            string color = real ? green : red;
            return $"<color={color}>{name}={real}</color>";
        }

        public static string FormatStatus(string name, bool real, bool forced)
        {
            if (forced && !real)
                return $"<color={yellow}>{name}</color>";
            return $"<color={(real ? green : red)}>{name}</color>";
        }

        public static void PrintStatus(Terminal context)
        {
            bool hasZNet = (bool)ZNet.instance;
            bool isServer = hasZNet && ZNet.instance.IsServer();
            bool isAdmin = hasZNet && ZNet.instance.LocalPlayerIsAdminOrHost();
            bool isCheats = context.IsCheatsEnabled();

            context.AddString("Override status:");
            context.AddString($"  cheats:  {FormatFlag("real", isCheats, false)}  {FormatFlag("override", Cheats, false)}  => {FormatFlag("effective", EffectiveCheats(isCheats), false)}");
            context.AddString($"  server:  {FormatFlag("real", isServer, false)}  {FormatFlag("override", Server, false)}  => {FormatFlag("effective", EffectiveServer(isServer), false)}");
            context.AddString($"  network: {FormatFlag("real", hasZNet, false)}  {FormatFlag("override", Network, false)}  => {FormatFlag("effective", EffectiveNetwork(hasZNet), false)}");
            context.AddString($"  secret:  {FormatFlag("override", Secret, false)}");
        }
    }

    // --- Core patches: bypass validation for admins ---

    [HarmonyPatch(typeof(Terminal), nameof(Terminal.IsCheatsEnabled))]
    public static class IsCheatsEnabledPatch
    {
        static void Postfix(ref bool __result)
        {
            if (__result) return;
            if (Overrides.EffectiveCheats(false))
            {
                __result = true;
                return;
            }
            if (ZNet.instance != null && ZNet.instance.LocalPlayerIsAdminOrHost())
                __result = true;
        }
    }

    [HarmonyPatch(typeof(Terminal.ConsoleCommand), nameof(Terminal.ConsoleCommand.IsValid))]
    public static class IsValidPatch
    {
        static void Postfix(Terminal.ConsoleCommand __instance, Terminal context, ref bool __result)
        {
            if (__result) return;

            bool hasZNet = (bool)ZNet.instance;
            bool isAdmin = hasZNet && ZNet.instance.LocalPlayerIsAdminOrHost();

            // For admins: bypass all checks (cheat, server, network)
            // OnlyServer is set by onlyAdmin flag in the constructor (OnlyServer = onlyServer || onlyAdmin)
            // so these commands are meant to run locally for admins, not on the server
            if (isAdmin)
            {
                bool cheats = !__instance.IsCheat || Overrides.EffectiveCheats(context.IsCheatsEnabled());
                bool network = !__instance.IsNetwork || Overrides.EffectiveNetwork(hasZNet);
                if (cheats && network)
                    __result = true;
                return;
            }

            // For non-admins: still respect overrides
            bool cheatsOk = !__instance.IsCheat || Overrides.EffectiveCheats(context.IsCheatsEnabled());
            bool networkOk = !__instance.IsNetwork || Overrides.EffectiveNetwork(hasZNet);
            bool serverOk = !__instance.OnlyServer || Overrides.EffectiveServer(hasZNet && ZNet.instance.IsServer());

            if (cheatsOk && networkOk && serverOk)
                __result = true;
        }
    }

    [HarmonyPatch(typeof(Terminal.ConsoleCommand), nameof(Terminal.ConsoleCommand.ShowCommand))]
    public static class ShowCommandPatch
    {
        static void Postfix(Terminal.ConsoleCommand __instance, ref bool __result)
        {
            if (__result) return;
            if (__instance.IsSecret && !Overrides.Secret) return;

            bool hasZNet = (bool)ZNet.instance;
            bool isAdmin = hasZNet && ZNet.instance.LocalPlayerIsAdminOrHost();

            if (isAdmin || Overrides.Secret)
                __result = true;
        }
    }

    // --- Diagnostics: colored error output when a command fails ---

    [HarmonyPatch(typeof(Terminal), nameof(Terminal.TryRunCommand))]
    public static class TryRunCommandPatch
    {
        static bool Prefix(Terminal __instance, string text, bool silentFail)
        {
            string[] parts = text.Split(' ');
            string cmdName = parts[0].ToLower();

            if (!Helpers.GetCommands().TryGetValue(cmdName, out var cmd))
                return true;

            if (cmd.IsValid(__instance))
                return true;

            if (silentFail)
                return true;

            bool hasZNet = (bool)ZNet.instance;
            bool isServer = hasZNet && ZNet.instance.IsServer();
            bool isAdmin = hasZNet && ZNet.instance.LocalPlayerIsAdminOrHost();
            bool cheatsEnabled = __instance.IsCheatsEnabled();

            string CV(string label, bool val, bool needsTrue)
            {
                string color = (val == needsTrue) ? Overrides.green : Overrides.red;
                return $"<color={color}>{label}={val}</color>";
            }

            __instance.AddString($"<color={Overrides.red}>'{cmdName}' failed validation. Diagnostics:</color>");
            __instance.AddString($"  {CV("IsCheat", cmd.IsCheat, false)}  {CV("IsCheatsEnabled", cheatsEnabled, true)}");
            __instance.AddString($"  {CV("OnlyServer", cmd.OnlyServer, false)}  {CV("IsServer", isServer, true)}");
            __instance.AddString($"  {CV("OnlyAdmin", cmd.OnlyAdmin, false)}  {CV("IsAdmin", isAdmin, true)}");
            __instance.AddString($"  {CV("IsNetwork", cmd.IsNetwork, false)}  {CV("HasZNet", hasZNet, true)}");
            __instance.AddString($"  {CV("RemoteCommand", cmd.RemoteCommand, false)}");
            __instance.AddString($"  {CV("IsSecret", cmd.IsSecret, false)}");
            __instance.AddString($"Tip: use <color={Overrides.yellow}>flags [flag]</color> to toggle overrides.");

            return false;
        }
    }

    // --- Mod list RPC ---

    public static class ModSync
    {
        private static Terminal _pendingContext;

        public static void Register()
        {
            ZRoutedRpc.instance.Register("HelpDesk_RequestMods", new Action<long>(OnRequestMods));
            ZRoutedRpc.instance.Register<string>("HelpDesk_ReceiveMods", new Action<long, string>(OnReceiveMods));
            ZRoutedRpc.instance.Register<long>("HelpDesk_RequestClientMods", new Action<long, long>(OnRequestClientMods));
            ZRoutedRpc.instance.Register<string, string>("HelpDesk_ReceiveClientMods", new Action<long, string, string>(OnReceiveClientMods));
        }

        // Server: receives request from requester, sends its own mods back and asks all clients to report
        private static void OnRequestMods(long sender)
        {
            if (!ZNet.instance.IsServer()) return;
            ZRoutedRpc.instance.InvokeRoutedRPC(sender, "HelpDesk_ReceiveMods", BuildModString());
            ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, "HelpDesk_RequestClientMods", sender);
        }

        // Server mods response → show on requester
        private static void OnReceiveMods(long sender, string data)
        {
            if (_pendingContext == null) return;
            PrintModList(_pendingContext, "Server", data);
        }

        // Client: receives request to report its mods to the original requester
        private static void OnRequestClientMods(long sender, long requesterPeerID)
        {
            if (ZNet.instance == null || ZNet.instance.IsServer()) return;
            if (ZNet.GetUID() == requesterPeerID) return; // requester ignores its own broadcast
            string playerName = Player.m_localPlayer != null ? Player.m_localPlayer.GetPlayerName() : "Unknown";
            ZRoutedRpc.instance.InvokeRoutedRPC(requesterPeerID, "HelpDesk_ReceiveClientMods", playerName, BuildModString());
        }

        // Requester: receives another client's mod list
        private static void OnReceiveClientMods(long sender, string playerName, string data)
        {
            if (_pendingContext == null) return;
            PrintModList(_pendingContext, playerName, data);
        }

        private static void PrintModList(Terminal context, string label, string data)
        {
            string[] lines = data.Split('\n');
            context.AddString($"<color={Overrides.green}>--- {label} mods ({lines.Length}) ---</color>");
            foreach (string line in lines)
            {
                string[] parts = line.Split('|');
                if (parts.Length == 3)
                    context.AddString($"  <color={Overrides.green}>{parts[0]}</color> <color={Overrides.yellow}>v{parts[1]}</color>  <color=#888888>{parts[2]}</color>");
            }
        }

        public static string BuildModString()
        {
            var entries = new List<string>();
            foreach (var p in BepInEx.Bootstrap.Chainloader.PluginInfos.Values)
                entries.Add($"{p.Metadata.Name}|{p.Metadata.Version}|{p.Metadata.GUID}");
            return string.Join("\n", entries);
        }

        public static void RequestFromServer(Terminal context)
        {
            _pendingContext = context;
            ZRoutedRpc.instance.InvokeRoutedRPC("HelpDesk_RequestMods");
        }
    }

    // --- Ping RPC ---

    public static class PingManager
    {
        private static FieldInfo _peersField;
        private static Terminal _pendingContext;
        private static long _requesterPeerID;
        private static readonly Dictionary<long, long> _probeTimestamps = new Dictionary<long, long>();
        private static readonly Dictionary<long, long> _results = new Dictionary<long, long>();
        private static List<ZNetPeer> _probedPeers = new List<ZNetPeer>();
        private static float _elapsed;
        private static bool _waiting;
        private const float Timeout = 3f;

        public static void Register()
        {
            ZRoutedRpc.instance.Register("HelpDesk_RequestPing", new Action<long>(OnRequestPing));
            ZRoutedRpc.instance.Register("HelpDesk_PingProbe", new Action<long>(OnPingProbe));
            ZRoutedRpc.instance.Register("HelpDesk_PingPong", new Action<long>(OnPingPong));
            ZRoutedRpc.instance.Register<string>("HelpDesk_PingResults", new Action<long, string>(OnPingResults));
        }

        private static List<ZNetPeer> GetPeers()
        {
            if (_peersField == null)
                _peersField = typeof(ZRoutedRpc).GetField("m_peers", BindingFlags.Instance | BindingFlags.NonPublic);
            return (List<ZNetPeer>)_peersField.GetValue(ZRoutedRpc.instance);
        }

        // Admin client: request pings from server
        public static void RequestPings(Terminal context)
        {
            _pendingContext = context;
            ZRoutedRpc.instance.InvokeRoutedRPC("HelpDesk_RequestPing");
        }

        // Host: run pings directly
        public static void RunPingsLocally(Terminal context)
        {
            StartProbing(context, 0);
        }

        // Server: admin requested pings
        private static void OnRequestPing(long sender)
        {
            if (!ZNet.instance.IsServer()) return;
            StartProbing(null, sender);
        }

        private static void StartProbing(Terminal context, long requesterPeerID)
        {
            _pendingContext = context;
            _requesterPeerID = requesterPeerID;
            _probeTimestamps.Clear();
            _results.Clear();
            _probedPeers = new List<ZNetPeer>();
            _elapsed = 0f;
            _waiting = true;

            foreach (var peer in GetPeers())
            {
                if (!peer.IsReady()) continue;
                _probeTimestamps[peer.m_uid] = DateTime.UtcNow.Ticks;
                _probedPeers.Add(peer);
                ZRoutedRpc.instance.InvokeRoutedRPC(peer.m_uid, "HelpDesk_PingProbe");
            }

            if (_probedPeers.Count == 0)
                FlushResults();
        }

        // Client: server probed us, pong back immediately
        private static void OnPingProbe(long sender)
        {
            ZRoutedRpc.instance.InvokeRoutedRPC("HelpDesk_PingPong");
        }

        // Server: client ponged back, record RTT
        private static void OnPingPong(long sender)
        {
            if (!_waiting) return;
            if (_probeTimestamps.TryGetValue(sender, out long ticks))
                _results[sender] = (DateTime.UtcNow.Ticks - ticks) / TimeSpan.TicksPerMillisecond;
            if (_results.Count >= _probedPeers.Count)
                FlushResults();
        }

        // Called from ZNet.Update on main thread — handles timeout
        public static void OnUpdate()
        {
            if (!_waiting) return;
            _elapsed += Time.deltaTime;
            if (_elapsed >= Timeout)
                FlushResults();
        }

        private static void FlushResults()
        {
            if (!_waiting) return;
            _waiting = false;

            var lines = new List<string>();
            foreach (var peer in _probedPeers)
            {
                string name = peer.m_playerName.Length > 0 ? peer.m_playerName : $"uid:{peer.m_uid}";
                string ms = _results.TryGetValue(peer.m_uid, out long val) ? val.ToString() : "timeout";
                lines.Add($"{name}|{ms}");
            }

            string data = string.Join("\n", lines);

            if (_requesterPeerID != 0)
                ZRoutedRpc.instance.InvokeRoutedRPC(_requesterPeerID, "HelpDesk_PingResults", data);
            else
                PrintResults(_pendingContext, data);

            _pendingContext = null;
        }

        // Client: server sent us results
        private static void OnPingResults(long sender, string data)
        {
            if (_pendingContext == null) return;
            PrintResults(_pendingContext, data);
            _pendingContext = null;
        }

        public static void PrintResults(Terminal context, string data)
        {
            if (context == null) return;
            if (string.IsNullOrEmpty(data))
            {
                context.AddString("No connected peers.");
                return;
            }
            context.AddString($"<color={Overrides.green}>--- Ping results ---</color>");
            foreach (string line in data.Split('\n'))
            {
                string[] parts = line.Split('|');
                if (parts.Length != 2) continue;
                bool isTimeout = parts[1] == "timeout";
                string color = isTimeout ? Overrides.red : Overrides.green;
                string display = isTimeout ? "timeout" : $"{parts[1]}ms";
                context.AddString($"  <color={Overrides.green}>{parts[0]}</color>  <color={color}>{display}</color>");
            }
        }
    }

    [HarmonyPatch(typeof(ZNet), "Start")]
    public static class ZNetStartPatch
    {
        static void Postfix()
        {
            ModSync.Register();
            PingManager.Register();
        }
    }

    [HarmonyPatch(typeof(ZNet), "Update")]
    public static class ZNetUpdatePatch
    {
        static void Postfix() => PingManager.OnUpdate();
    }

    // --- Commands: flags toggle + enhanced help ---

    [HarmonyPatch(typeof(Terminal), "InitTerminal")]
    public static class CommandRegistration
    {
        static void Postfix()
        {
            // flags — admin cheats override toggle
            new Terminal.ConsoleCommand("flags", "[flag] toggle overrides: cheats, server, network, secret. No args = show status.", delegate(Terminal.ConsoleEventArgs args)
            {
                if (args.Length < 2)
                {
                    Overrides.PrintStatus(args.Context);
                    return;
                }

                string flag = args[1].ToLower();
                switch (flag)
                {
                    case "cheats":
                    case "cheat":
                        Overrides.Cheats = !Overrides.Cheats;
                        args.Context.AddString($"Cheats override: <color={(Overrides.Cheats ? Overrides.green : Overrides.red)}>{Overrides.Cheats}</color>");
                        break;
                    case "server":
                        Overrides.Server = !Overrides.Server;
                        args.Context.AddString($"Server override: <color={(Overrides.Server ? Overrides.green : Overrides.red)}>{Overrides.Server}</color>");
                        break;
                    case "network":
                        Overrides.Network = !Overrides.Network;
                        args.Context.AddString($"Network override: <color={(Overrides.Network ? Overrides.green : Overrides.red)}>{Overrides.Network}</color>");
                        break;
                    case "secret":
                        Overrides.Secret = !Overrides.Secret;
                        args.Context.AddString($"Secret override: <color={(Overrides.Secret ? Overrides.green : Overrides.red)}>{Overrides.Secret}</color>");
                        break;
                    case "all":
                        bool allOn = Overrides.Cheats && Overrides.Server && Overrides.Network && Overrides.Secret;
                        Overrides.Cheats = !allOn;
                        Overrides.Server = !allOn;
                        Overrides.Network = !allOn;
                        Overrides.Secret = !allOn;
                        string state = !allOn ? $"<color={Overrides.green}>ON</color>" : $"<color={Overrides.red}>OFF</color>";
                        args.Context.AddString($"All overrides: {state}");
                        break;
                    case "off":
                    case "reset":
                        Overrides.Cheats = false;
                        Overrides.Server = false;
                        Overrides.Network = false;
                        Overrides.Secret = false;
                        args.Context.AddString($"All overrides: <color={Overrides.red}>OFF</color>");
                        break;
                    default:
                        args.Context.AddString($"Unknown flag '{flag}'. Use: cheats, server, network, secret, all, off");
                        break;
                }

                Helpers.UpdateCommandList(args.Context);
            }, isCheat: false, isNetwork: false, onlyServer: false, isSecret: false, allowInDevBuild: false, () =>
                new List<string> { "cheats", "server", "network", "secret", "all", "off" });

            // Enhanced help command
            new Terminal.ConsoleCommand("help", "Shows all console commands with permission status", delegate(Terminal.ConsoleEventArgs args)
            {
                bool hasZNet = (bool)ZNet.instance;
                bool realServer = hasZNet && ZNet.instance.IsServer();
                bool realAdmin = hasZNet && ZNet.instance.LocalPlayerIsAdminOrHost();
                bool realCheats = args.Context.IsCheatsEnabled();

                var allowed = new List<string>();
                var blocked = new List<string>();

                foreach (var kvp in Helpers.GetCommands())
                {
                    var cmd = kvp.Value;
                    if (cmd.Command == "help") continue;

                    var tags = new List<string>();
                    if (cmd.IsCheat) tags.Add(Overrides.FormatStatus("cheat", realCheats, Overrides.Cheats));
                    if (cmd.OnlyServer) tags.Add(Overrides.FormatStatus("server", realServer, Overrides.Server));
                    if (cmd.OnlyAdmin) tags.Add(Overrides.FormatStatus("admin", realAdmin, false));
                    if (cmd.IsNetwork) tags.Add(Overrides.FormatStatus("network", hasZNet, Overrides.Network));
                    if (cmd.RemoteCommand) tags.Add($"<color={Overrides.green}>remote</color>");
                    if (cmd.IsSecret) tags.Add(Overrides.FormatStatus("secret", false, Overrides.Secret));
                    string tagStr = tags.Count > 0 ? " [" + string.Join(", ", tags) + "]" : "";

                    string line = cmd.Command + " - " + cmd.Description + tagStr;

                    if (cmd.IsValid(args.Context))
                        allowed.Add(line);
                    else
                        blocked.Add(line);
                }

                allowed.Sort();
                blocked.Sort();

                args.Context.AddString($"<color={Overrides.green}>--- Allowed ({allowed.Count}) ---</color>");
                foreach (string line in allowed)
                    args.Context.AddString("  " + line);

                if (blocked.Count > 0)
                {
                    args.Context.AddString($"<color={Overrides.red}>--- Blocked ({blocked.Count}) ---</color>");
                    foreach (string line in blocked)
                        args.Context.AddString("  " + line);
                }

                args.Context.AddString("");
                args.Context.AddString("Context: "
                    + Overrides.FormatFlag("cheats", realCheats, Overrides.Cheats) + ", "
                    + Overrides.FormatFlag("server", realServer, Overrides.Server));
            });

            // ping — measure RTT to all connected clients
            new Terminal.ConsoleCommand("ping", "Measure ping to all connected clients", delegate(Terminal.ConsoleEventArgs args)
            {
                if (ZNet.instance == null)
                {
                    args.Context.AddString("Not connected.");
                    return;
                }
                args.Context.AddString($"<color={Overrides.yellow}>Pinging all peers...</color>");
                if (ZNet.instance.IsServer())
                    PingManager.RunPingsLocally(args.Context);
                else
                    PingManager.RequestPings(args.Context);
            });

            // mods — list loaded BepInEx plugins on client and server
            new Terminal.ConsoleCommand("mods", "List loaded BepInEx mods on client and server", delegate(Terminal.ConsoleEventArgs args)
            {
                var plugins = BepInEx.Bootstrap.Chainloader.PluginInfos;
                args.Context.AddString($"<color={Overrides.green}>--- Client mods ({plugins.Count}) ---</color>");
                foreach (var kvp in plugins)
                {
                    var meta = kvp.Value.Metadata;
                    args.Context.AddString($"  <color={Overrides.green}>{meta.Name}</color> <color={Overrides.yellow}>v{meta.Version}</color>  <color=#888888>{meta.GUID}</color>");
                }

                if (ZNet.instance == null) return;

                if (!ZNet.instance.IsServer())
                {
                    args.Context.AddString($"<color={Overrides.yellow}>Requesting server mod list...</color>");
                    ModSync.RequestFromServer(args.Context);
                }
                else
                {
                    args.Context.AddString($"<color=#888888>(Host/server — server mods same as client)</color>");
                }
            });
        }
    }
}
