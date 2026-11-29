// DualBladesSpeed 1.0.0: plays the Dual Blades attack actions of the main player faster (default x2).
// An action counts as an attack when it is in weapon action set 3 and its id is between
// MinActionId and MaxActionId (weapon-specific attacks; common actions such as moving,
// evading, slinger and clutch have lower ids), plus ExtraActions, minus ExcludeActions.
// Dual Blades action numbers used by the defaults (set 3): 3:92 is Blade Dance (an attack, uses Speed), 3:100 is standing
//   in Demon Mode (ExcludeActions: normal speed), 3:101-3:104 are the Demon Mode walk, walk end, turn and walk turn
//   (SpecialSpeeds). With LogActions on, every Dual Blades action is written with its number and its name from the
//   game's action list, so the numbers can be checked in game.
// Speed and every SpecialSpeeds value are kept between 1 and 10.
// The speed lock: the locked layer's address is kept, the lock is removed by that address on every exit path (also when
//   the player is gone), and the speed is written back to the layer (SharpPluginLoader's UnlockSpeed only removes the
//   layer from its list and leaves the last speed in place). SnsClawInstant and TravelQuick use the same lock of
//   SharpPluginLoader; before removing it, this plugin checks that the lock still holds the speed it set itself.
// SoloOnly (default false): when true, attacks are only sped up while no other hunter is in your stage and the quest session has at
//   most one member (the same check as SlingerAutoLoad). Checked every 0.25 s with reads only; one "not solo" reading
//   ends the speed-up at once, "solo" must be read for 2 s without a break before it starts again (also after every
//   loading screen). The check needs game build 421810; on another build the speed-up stays off while SoloOnly is true.
// Note: ModMenu (the optional menu mod) reads the private fields _config and _special by name; keep those names.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using SharpPluginLoader.Core;
using SharpPluginLoader.Core.Actions;
using SharpPluginLoader.Core.Components;
using SharpPluginLoader.Core.Configuration;
using SharpPluginLoader.Core.Entities;

namespace DualBladesSpeed
{
    public class Config : IConfig
    {
        public string Name { get; set; } = "DualBladesSpeed";
        // SharpPluginLoader's config-format field. This is not the mod version.
        public string Version { get; set; } = "1";
        public bool Enabled { get; set; } = true;
        // Playback speed of the attack actions (1 = normal speed). Kept between 1 and 10.
        public float Speed { get; set; } = 2.0f;
        public int ActionSet { get; set; } = 3;
        public int MinActionId { get; set; } = 70;
        public int MaxActionId { get; set; } = 999;
        public List<string> ExtraActions { get; set; } = new();
        // Standing in Demon Mode (3:100) plays at normal speed.
        public List<string> ExcludeActions { get; set; } = new() { "3:100" };
        // Per-action speed that overrides Speed, written as "set:id": speed (kept between 1 and 10).
        // Default: Demon Mode walk, walk end, turn and walk turn (3:101-3:104) at x2, so a higher Speed does not make
        // walking in Demon Mode faster too.
        public Dictionary<string, float> SpecialSpeeds { get; set; } = new() { { "3:101", 2.0f }, { "3:102", 2.0f }, { "3:103", 2.0f }, { "3:104", 2.0f } };
        // Writes every Dual Blades action (number, name, speed) to the SharpPluginLoader log.
        public bool LogActions { get; set; } = false;
        // true = only while no other hunter is in your stage and the quest session has at most one member.
        // false (the default) = also in multiplayer; then no solo reading is taken at all.
        public bool SoloOnly { get; set; } = false;
    }

    // Decides "solo" from single readings: one "not solo" reading turns it off at once; "solo" must be read without a
    // break for SettleSeconds before it turns on again, so readings that change back and forth cannot switch the plugin
    // on and off at every check. A pause of more than MaxGapSeconds between readings (no player, for example while
    // loading) also turns it off, so after every loading screen solo must be read for SettleSeconds again (the other
    // hunters and the quest session may not be filled in yet at the first readings). Starts off: nothing is done until
    // solo has been read for SettleSeconds.
    internal sealed class SoloGate
    {
        public const double CheckSeconds = 0.25, SettleSeconds = 2.0, MaxGapSeconds = 1.0;
        public const string AfterPause = "waiting after a pause (loading)";
        public bool Solo { get; private set; }
        public string Reason { get; private set; } = "not checked yet";
        // true while it is off only because of a pause (no "not solo" reading since), so the plugins need not log it
        public bool OffForPauseOnly { get; private set; }
        private double _next = double.MinValue, _soloSince = -1, _last = double.NaN;

        // true when a reading is due now (at most every CheckSeconds)
        public bool Due(double now)
        {
            if (now < _next) return false;
            _next = now + CheckSeconds;
            return true;
        }

        // reason: null when this reading says solo, otherwise why not. Returns true when Solo changed, and also when a
        // gate that was off only because of a pause gets a real "not solo" reading (so the plugins can log it).
        public bool Feed(double now, string reason)
        {
            bool changed = false;
            if (!double.IsNaN(_last) && now - _last > MaxGapSeconds)
            {
                _soloSince = -1;
                if (Solo)
                {
                    Solo = false;
                    Reason = AfterPause;
                    OffForPauseOnly = true;
                    changed = true;
                }
            }
            _last = now;
            if (reason != null)
            {
                _soloSince = -1;
                Reason = reason;
                bool wasPauseOnly = OffForPauseOnly;
                OffForPauseOnly = false;
                if (!Solo) return changed || wasPauseOnly;
                Solo = false;
                return true;
            }
            if (Solo) return false;
            if (_soloSince < 0) _soloSince = now;
            if (now - _soloSince < SettleSeconds) return changed;
            Solo = true;
            Reason = null;
            return true;
        }
    }

    public unsafe class Plugin : IPlugin
    {
        public string Name => "DualBladesSpeed";
        public string Author => "LoneWolfYamamoto";
        private const string Ver = "1.0.0";
        private const float MinSpeed = 1f, MaxSpeed = 10f;

        private Config _config;
        private readonly HashSet<(int, int)> _extra = new();
        private readonly HashSet<(int, int)> _exclude = new();
        private readonly Dictionary<(int, int), float> _special = new();
        private float _lockedSpeed;
        private bool _locked;
        private int _notAttackFrames;
        private IntPtr _lockedLayer = IntPtr.Zero;   // native address of the layer that was locked
        private float _savedSpeed = 1f;              // the layer's speed before the lock
        private int _errors;
        private readonly Dictionary<(int, int), string> _names = new(); // action names for LogActions

        public PluginData Initialize() => new PluginData();

        // Writes an unexpected error to the log, at most a few times, so a per-frame error cannot flood it.
        private void Error(string where, Exception e)
        {
            if (_errors >= 5) return;
            _errors++;
            try { Log.Warn($"[DualBladesSpeed] error in {where}: {e.GetType().Name}: {e.Message}{(_errors == 5 ? " (further errors are not logged)" : "")}"); } catch { }
        }

        private static float ClampSpeed(float v)
        {
            if (float.IsNaN(v) || float.IsInfinity(v)) return MinSpeed;
            return Math.Min(MaxSpeed, Math.Max(MinSpeed, v));
        }

        private static void Parse(List<string> src, HashSet<(int, int)> dst, string what)
        {
            dst.Clear();
            foreach (var s in src ?? new List<string>())
            {
                var parts = (s ?? "").Split(':');
                if (parts.Length == 2 && int.TryParse(parts[0], out var set) && int.TryParse(parts[1], out var id))
                    dst.Add((set, id));
                else
                    Log.Warn($"[DualBladesSpeed] ignored a bad entry in {what}: {s}");
            }
        }

        public void OnLoad()
        {
            try
            {
                try
                {
                    _config = ConfigManager.GetConfig<Config>(this);
                }
                catch (Exception e)
                {
                    Log.Warn($"[DualBladesSpeed] could not read the config, using defaults: {e.Message}");
                    _config = new Config();
                }
                // values out of range are replaced by the nearest allowed value (also in the saved file)
                _config.Speed = ClampSpeed(_config.Speed);
                _config.SpecialSpeeds ??= new Dictionary<string, float>();
                foreach (var k in _config.SpecialSpeeds.Keys.ToList())
                    _config.SpecialSpeeds[k] = ClampSpeed(_config.SpecialSpeeds[k]);
                try { ConfigManager.SaveConfig<Config>(this); } // writes the file with defaults on first run
                catch (Exception e) { Log.Warn($"[DualBladesSpeed] could not save the config: {e.Message}"); }

                Parse(_config.ExtraActions, _extra, "ExtraActions");
                Parse(_config.ExcludeActions, _exclude, "ExcludeActions");
                _special.Clear();
                foreach (var kv in _config.SpecialSpeeds)
                {
                    var parts = (kv.Key ?? "").Split(':');
                    if (parts.Length == 2 && int.TryParse(parts[0], out var set) && int.TryParse(parts[1], out var id))
                        _special[(set, id)] = ClampSpeed(kv.Value);
                    else
                        Log.Warn($"[DualBladesSpeed] ignored a bad entry in SpecialSpeeds: {kv.Key}");
                }
                InitExe();
                Log.Info($"[DualBladesSpeed] loaded {Ver}: enabled={_config.Enabled}, speed={_config.Speed:0.###}, attacks={_config.ActionSet}:{_config.MinActionId}-{_config.MaxActionId}, extra={_extra.Count}, exclude={_exclude.Count}, special={string.Join(",", _special.Select(k => $"{k.Key.Item1}:{k.Key.Item2}=x{k.Value:0.###}"))}, log actions={_config.LogActions}, solo only={_config.SoloOnly}, build {(_memOk ? "421810" : "NOT 421810")}");
                if (_config.SoloOnly && !_memOk)
                    Log.Warn("[DualBladesSpeed] SoloOnly needs game build 421810; on this build the speed-up stays off. Set SoloOnly to false to use it anyway.");
            }
            catch (Exception e)
            {
                _config ??= new Config();
                Error("OnLoad", e);
            }
        }

        // at unload the lock is removed and, when it is still this plugin's and the main player still has the locked layer,
        // the speed is written back to it. The player is only looked up while a lock is held (OnUnload may run on another
        // thread than the game's).
        public void OnUnload()
        {
            try { Unlock(_locked ? TryMainPlayer() : null, "unload"); }
            catch (Exception e) { Error("OnUnload", e); }
        }

        private static Player TryMainPlayer()
        {
            try { return Player.MainPlayer; } catch { return null; }
        }

        private static bool IsMainPlayer(Player player)
        {
            var main = Player.MainPlayer;
            return main != null && player != null && main.Instance == player.Instance;
        }

        // Returns the speed for an action, or 0 when the action is not sped up.
        private float SpeedFor(int set, int id)
        {
            if (_exclude.Contains((set, id))) return 0f;
            if (_special.TryGetValue((set, id), out var sp)) return ClampSpeed(sp);
            if (_extra.Contains((set, id))) return ClampSpeed(_config.Speed);
            return set == _config.ActionSet && id >= _config.MinActionId && id <= _config.MaxActionId ? ClampSpeed(_config.Speed) : 0f;
        }

        // The action's name from the game's action list (only used for LogActions). Cached except for set 1 (the common
        // list), which differs between hub and field.
        private string NameOf(Player player, int set, int id)
        {
            if (set != 1 && _names.TryGetValue((set, id), out var n)) return n;
            n = "?";
            try
            {
                var ac = player.ActionController;
                if (ac != null)
                {
                    var list = ac.GetActionList(set);
                    if (list.Actions != IntPtr.Zero && list.Count > 0 && list.Count <= 4000 && id >= 0 && id < list.Count)
                    {
                        var a = list[id];
                        if (a != null && a.Instance != IntPtr.Zero && !string.IsNullOrEmpty(a.Name)) n = a.Name;
                    }
                }
            }
            catch { n = "?"; }
            if (set != 1) _names[(set, id)] = n;
            return n;
        }

        public void OnPlayerAction(Player player, ref ActionInfo action)
        {
            try
            {
                if (_config == null || !IsMainPlayer(player)) return;
                bool db = player.CurrentWeaponType == WeaponType.DualBlades;
                if (!db) { if (_locked) Unlock(player, "not dual blades"); return; }

                int set = action.ActionSet, id = action.ActionId;
                float speed = SpeedFor(set, id);
                UpdateSolo(player); // a reading is due at once after a pause (loading), so a stale "solo" is never used here
                bool soloOk = SoloAllowed();
                if (_config.LogActions)
                    Log.Info($"[DualBladesSpeed] action {set}:{id} {NameOf(player, set, id)}{(speed > 0f ? (soloOk ? $" (x{speed:0.###})" : " (not sped up: not solo)") : "")}");

                if (speed > 0f && _config.Enabled && soloOk)
                {
                    try
                    {
                        var layer = player.AnimationLayer;
                        if (layer == null) return;
                        if (_locked && _lockedLayer != IntPtr.Zero && _lockedLayer != layer.Instance)
                            Unlock(player, "animation layer changed");
                        if (!_locked)
                        {
                            try { _savedSpeed = layer.Speed; } catch { _savedSpeed = 1f; }
                        }
                        layer.LockSpeed(speed);
                        _lockedLayer = layer.Instance;
                        _locked = true;
                        _lockedSpeed = speed;
                        _notAttackFrames = 0;
                    }
                    catch (Exception e) { Error("speed lock", e); }
                }
                else if (_locked)
                {
                    Unlock(player, !soloOk ? "not solo" : $"next action {set}:{id}");
                }
            }
            catch (Exception e) { Error("OnPlayerAction", e); }
        }

        public void OnUpdate(float deltaTime)
        {
            try
            {
                if (_config == null) return;
                var main = Player.MainPlayer;
                UpdateSolo(main);
                if (!_locked) return;
                if (main == null) { Unlock(null, "player gone"); return; }
                if (!_config.Enabled) { Unlock(main, "disabled"); return; }
                if (!SoloAllowed()) { Unlock(main, $"not solo: {_solo.Reason}"); return; }
                if (main.CurrentWeaponType != WeaponType.DualBlades) { Unlock(main, "weapon"); return; }
                bool attack = true;
                try
                {
                    var ac = main.ActionController;
                    if (ac != null)
                    {
                        var cur = ac.CurrentAction;
                        attack = SpeedFor(cur.ActionSet, cur.ActionId) > 0f;
                    }
                }
                catch { }
                _notAttackFrames = attack ? 0 : _notAttackFrames + 1;
                if (_notAttackFrames > 2) Unlock(main, "attack finished");
            }
            catch (Exception e) { Error("OnUpdate", e); }
        }

        public void OnWeaponChange(Player player, WeaponType weaponType, int weaponId)
        {
            try
            {
                if (IsMainPlayer(player)) _names.Clear();
                if (_locked && IsMainPlayer(player)) Unlock(player, "weapon change");
            }
            catch (Exception e) { Error("OnWeaponChange", e); }
        }

        public void OnQuestLeave(int questId)
        {
            try
            {
                _names.Clear();
                if (_locked) Unlock(Player.MainPlayer, "quest leave");
            }
            catch (Exception e) { Error("OnQuestLeave", e); }
        }

        // the speed to write back: the speed seen before the lock when it looks normal (0.9-1.1), otherwise 1
        private float BackSpeed() => _savedSpeed >= 0.9f && _savedSpeed <= 1.1f ? _savedSpeed : 1f;

        private void Unlock(Player player, string why)
        {
            if (!_locked) return;
            _locked = false;
            string done;
            try
            {
                // SharpPluginLoader keeps one speed lock per layer, shared by every plugin (SnsClawInstant and TravelQuick
                // use it too). It is only removed when it still holds the speed this plugin set. Reading and removing the
                // entry only touch SharpPluginLoader's list (no game memory), so this is safe even when the player is gone.
                float? held = _lockedLayer != IntPtr.Zero ? new AnimationLayerComponent(_lockedLayer).LockedSpeed : null;
                if (held.HasValue && held.Value == _lockedSpeed)
                {
                    new AnimationLayerComponent(_lockedLayer).UnlockSpeed();
                    var layer = player?.AnimationLayer;
                    if (layer != null && layer.Instance == _lockedLayer)
                    {
                        float back = BackSpeed();
                        layer.Speed = back;
                        done = $"speed set to {back:0.###}";
                    }
                    else done = "lock removed; speed not written (player or layer changed)";
                }
                else done = held.HasValue ? $"the lock is now x{held.Value:0.##} from another plugin; left alone" : "the lock was already removed by another plugin";
            }
            catch (Exception e) { done = "failed: " + e.Message; }
            _lockedLayer = IntPtr.Zero;
            if (_config != null && _config.LogActions) Log.Info($"[DualBladesSpeed] speed back to normal ({why}): {done}");
        }

        // ---------- SoloOnly: is another hunter here? (reads only) ----------
        private const uint Build421810 = 0x66D13CB6;   // PE timestamp of game build 421810
        // offsets from the start of the exe (build 421810) of the pointers to the game's player manager (sPlayer) and to
        // its network object (the quest session)
        private const long RvaPlayerMgr = 0x500ECA0, RvaNet = 0x51C46B8;

        private readonly SoloGate _solo = new();
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private long _exe;
        private bool _memOk;
        private int _soloLogs;

        [DllImport("kernel32.dll", SetLastError = false)]
        private static extern bool ReadProcessMemory(IntPtr process, IntPtr address, void* buffer, nint size, out nint done);
        private static readonly IntPtr Self = new(-1); // GetCurrentProcess() pseudo handle

        private static bool Plausible(long p) => p >= 0x10000 && p < 0x7FFF_FFFF_0000 && (p & 7) == 0;

        // ReadProcessMemory on the own process returns false instead of crashing when an address is wrong
        private static bool TryRead<T>(long address, out T value) where T : unmanaged
        {
            value = default;
            if (address < 0x10000 || address >= 0x7FFF_FFFF_0000) return false;
            T v;
            if (!ReadProcessMemory(Self, new IntPtr(address), &v, sizeof(T), out var n) || n != sizeof(T)) return false;
            value = v;
            return true;
        }

        private static bool TryReadBytes(long address, byte[] buf, int len)
        {
            if (address < 0x10000 || address >= 0x7FFF_FFFF_0000 || len <= 0 || len > buf.Length) return false;
            fixed (byte* p = buf) return ReadProcessMemory(Self, new IntPtr(address), p, len, out var n) && n == len;
        }

        private static long Ptr(long address) => TryRead(address, out long v) && Plausible(v) ? v : 0;
        private static byte U8(long address, byte fallback = 0xFF) => TryRead(address, out byte v) ? v : fallback;

        private void InitExe()
        {
            try
            {
                var m = Process.GetCurrentProcess().MainModule;
                _exe = m != null ? m.BaseAddress.ToInt64() : 0;
            }
            catch { _exe = 0; }
            uint ts = 0;
            if (_exe != 0 && TryRead(_exe + 0x3C, out int lfanew) && lfanew > 0 && lfanew < 0x1000) TryRead(_exe + lfanew + 8, out ts);
            _memOk = ts == Build421810;
        }

        // null when no other hunter is in the stage and the quest session has at most one member, otherwise why not.
        // exe = start of the game's exe, pl = the main player's object.
        internal static string NotSoloReason(long exe, long pl)
        {
            long sp = Ptr(exe + RvaPlayerMgr);
            if (sp == 0) return "player list not readable";
            // the player manager's 24 hunter slots: another active hunter object means another hunter in this stage
            for (int i = 0; i < 24; i++)
            {
                long p = Ptr(sp + 0x58 + i * 0x740L);
                if (p != 0 && p != pl && (U8(p + 0xC, 0) & 0xE) != 0) return "another hunter in the stage";
            }
            // the quest session (only while one is open): 16 member entries of 0x130 bytes, first byte != 0 when in use
            long net = Ptr(exe + RvaNet);
            long s0 = net != 0 ? Ptr(net + 0x258) : 0;
            long db0 = s0 != 0 ? Ptr(s0 + 0x10) : 0;
            if (db0 != 0 && (U8(db0 + 0xBFF0, 0) & 1) != 0)
            {
                var flags = new byte[16 * 0x130];
                if (!TryReadBytes(db0 + 0x66D0, flags, flags.Length)) return "quest session not readable";
                int members = 0;
                for (int i = 0; i < 16; i++) if (flags[i * 0x130] != 0) members++;
                if (members > 1) return $"{members} members in the quest session";
            }
            return null;
        }

        private bool SoloAllowed() => !_config.SoloOnly || _solo.Solo;

        // Reads the solo state at most every SoloGate.CheckSeconds while SoloOnly is on and the main player exists.
        private void UpdateSolo(Player main)
        {
            if (!_config.SoloOnly || main == null) return;
            double now = _clock.Elapsed.TotalSeconds;
            if (!_solo.Due(now)) return;
            string why;
            if (!_memOk) why = "game build is not 421810";
            else
            {
                try { why = NotSoloReason(_exe, main.Instance.ToInt64()); }
                catch (Exception e) { why = "solo check failed: " + e.GetType().Name; }
            }
            if (!_solo.Feed(now, why)) return;
            // the routine pause after a loading screen (and the "solo" after it) is not logged
            if (_solo.OffForPauseOnly) return;
            // a change of the solo state (towards solo at most once every SoloGate.SettleSeconds); only the first ones are logged
            if (_soloLogs >= 20) return;
            _soloLogs++;
            Log.Info((_solo.Solo ? "[DualBladesSpeed] solo: speed-up on" : $"[DualBladesSpeed] not solo ({_solo.Reason}): speed-up paused") +
                     (_soloLogs == 20 ? " (further changes are not logged)" : ""));
        }
    }
}
