// DualBladesSpeed 1.0.1: plays the Dual Blades attack actions of the main player faster (default x2).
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
    }

    public unsafe class Plugin : IPlugin
    {
        public string Name => "DualBladesSpeed";
        public string Author => "LoneWolfYamamoto";
        private const string Ver = "1.0.1";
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

        public void OnImGuiFreeRender() => EmbeddedModMenu.EmbeddedMenu.Draw();

        public void OnLoad()
        {
            EmbeddedModMenu.EmbeddedMenu.Attach(this);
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
                Log.Info($"[DualBladesSpeed] loaded {Ver}: enabled={_config.Enabled}, speed={_config.Speed:0.###}, attacks={_config.ActionSet}:{_config.MinActionId}-{_config.MaxActionId}, extra={_extra.Count}, exclude={_exclude.Count}, special={string.Join(",", _special.Select(k => $"{k.Key.Item1}:{k.Key.Item2}=x{k.Value:0.###}"))}, log actions={_config.LogActions}, build {(_memOk ? "421810" : "NOT 421810")}");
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
            EmbeddedModMenu.EmbeddedMenu.Detach();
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
                if (_config.LogActions)
                    Log.Info($"[DualBladesSpeed] action {set}:{id} {NameOf(player, set, id)}{(speed > 0f ? $" (x{speed:0.###})" : "")}");

                if (speed > 0f && _config.Enabled)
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
                    Unlock(player, $"next action {set}:{id}");
                }
            }
            catch (Exception e) { Error("OnPlayerAction", e); }
        }

        public void OnUpdate(float deltaTime)
        {
            EmbeddedModMenu.EmbeddedMenu.Update();
            try
            {
                if (_config == null) return;
                var main = Player.MainPlayer;
                if (!_locked) return;
                if (main == null) { Unlock(null, "player gone"); return; }
                if (!_config.Enabled) { Unlock(main, "disabled"); return; }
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

        // ---------- the game build, for the line written to the log at load (reads only) ----------
        private const uint Build421810 = 0x66D13CB6;   // PE timestamp of game build 421810
        private bool _memOk;

        [DllImport("kernel32.dll", SetLastError = false)]
        private static extern bool ReadProcessMemory(IntPtr process, IntPtr address, void* buffer, nint size, out nint done);
        private static readonly IntPtr Self = new(-1); // GetCurrentProcess() pseudo handle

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

        private void InitExe()
        {
            long exe;
            try
            {
                var m = Process.GetCurrentProcess().MainModule;
                exe = m != null ? m.BaseAddress.ToInt64() : 0;
            }
            catch { exe = 0; }
            uint ts = 0;
            if (exe != 0 && TryRead(exe + 0x3C, out int lfanew) && lfanew > 0 && lfanew < 0x1000) TryRead(exe + lfanew + 8, out ts);
            _memOk = ts == Build421810;
        }
    }
}
