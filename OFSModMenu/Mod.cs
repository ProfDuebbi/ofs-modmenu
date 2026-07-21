using System;
using System.Collections.Generic;
using MelonLoader;
using HarmonyLib;
using UnityEngine;
using UnityEngine.InputSystem;
using Il2Cpp;
using Il2CppGameCreator.Runtime.Characters;
using Il2CppGameCreator.Runtime.Cameras;

[assembly: MelonInfo(typeof(OFSModMenu.ModMenuMod), "OFS ModMenu", "2.4.0", "local")]
[assembly: MelonGame(null, null)]

namespace OFSModMenu
{
    // Zentraler Zustand. Alle Patches und das Menue lesen nur von hier.
    public static class Cheats
    {
        // Werkzeuge
        public static bool ToolsOn = true;
        public static float SpeedMult = 3.0f;
        public static float SizeMult = 1.0f;

        // Spieler
        public static bool SpeedBoostOn = false;
        public static float MoveMult = 1.0f;
        public static bool InfiniteStamina = false;

        // Behaelter
        public static float CapMult = 1.0f;

        // Geld
        public static readonly int[] Amounts = { 1000, 10000, 100000, 1000000 };
        public static int AmountIndex = 1;
        public static int Amount { get { return Amounts[Mathf.Clamp(AmountIndex, 0, Amounts.Length - 1)]; } }
    }

    public class ModMenuMod : MelonMod
    {
        // Basiswerte des Spielers, damit Multiplikatoren sich nicht aufschaukeln
        static Character _player;
        static float _baseSpeed;
        static float _lastWritten = float.NaN;
        static bool _baseCaptured;
        static float _rescanTimer;
        static bool _wasMenuOpen;

        public override void OnInitializeMelon()
        {
            Menu.Init(BuildRows());
            LoggerInstance.Msg("OFS ModMenu 2.4 geladen. F8 = Menue.");
        }

        // ---------- Menue-Definition ----------

        static List<Row> BuildRows()
        {
            var rows = new List<Row>();

            rows.Add(Row.Header("Werkzeuge"));
            rows.Add(Row.Toggle("Trainer aktiv", () => Cheats.ToolsOn, v => Cheats.ToolsOn = v));
            rows.Add(Row.Slider("Grab-Tempo", () => Cheats.SpeedMult, v => Cheats.SpeedMult = v, 1f, 10f, 0.5f));
            rows.Add(Row.Slider("Grab-Groesse", () => Cheats.SizeMult, v => Cheats.SizeMult = v, 1f, 4f, 0.25f));

            rows.Add(Row.Header("Geld & Level"));
            rows.Add(Row.Slider("Betrag", () => Cheats.AmountIndex, v => Cheats.AmountIndex = (int)v,
                                0f, Cheats.Amounts.Length - 1, 1f, "", "0"));
            rows.Add(Row.Info("Gewaehlter Betrag", () => Cheats.Amount.ToString("N0")));
            rows.Add(Row.Action("Geld gutschreiben", AddMoney));
            rows.Add(Row.Action("XP gutschreiben", AddXP));
            rows.Add(Row.Action("Level +1", LevelUp));
            rows.Add(Row.Info("Kontostand", MoneyInfo));

            rows.Add(Row.Header("Spieler"));
            rows.Add(Row.Toggle("Tempo-Boost", () => Cheats.SpeedBoostOn, v => Cheats.SpeedBoostOn = v));
            rows.Add(Row.Slider("Laufgeschwindigkeit", () => Cheats.MoveMult, v => Cheats.MoveMult = v, 1f, 5f, 0.25f));
            rows.Add(Row.Toggle("Unendliche Ausdauer", () => Cheats.InfiniteStamina, v => Cheats.InfiniteStamina = v));

            rows.Add(Row.Header("Behaelter"));
            rows.Add(Row.Slider("Kapazitaet", () => Cheats.CapMult, v => Cheats.CapMult = v, 1f, 10f, 1f));
            rows.Add(Row.Info("Gilt fuer", () => "Rucksack, Sack, LKW"));

            return rows;
        }

        // ---------- Geld / Level ----------

        static FactoryManager FM()
        {
            try { return FactoryManager.Instance; }
            catch { return null; }
        }

        static string MoneyInfo()
        {
            var fm = FM();
            if (fm == null) return "-";
            try { return fm.Money.ToString("N0") + "  Lv " + fm.Level; }
            catch { return "-"; }
        }

        static void AddMoney()
        {
            var fm = FM();
            if (fm == null) { MelonLogger.Warning("FactoryManager noch nicht bereit."); return; }
            try
            {
                fm.AddMoney(Cheats.Amount, EconomyType.EconomyType_Sale);
                MelonLogger.Msg("Geld +" + Cheats.Amount.ToString("N0"));
            }
            catch (Exception e) { MelonLogger.Error("AddMoney: " + e.Message); }
        }

        static void AddXP()
        {
            var fm = FM();
            if (fm == null) { MelonLogger.Warning("FactoryManager noch nicht bereit."); return; }
            try
            {
                fm.AddXP(Cheats.Amount, EconomyType.EconomyType_Sale);
                MelonLogger.Msg("XP +" + Cheats.Amount.ToString("N0"));
            }
            catch (Exception e) { MelonLogger.Error("AddXP: " + e.Message); }
        }

        static void LevelUp()
        {
            var fm = FM();
            if (fm == null) { MelonLogger.Warning("FactoryManager noch nicht bereit."); return; }
            try
            {
                fm.SetLevel(fm.Level + 1);
                MelonLogger.Msg("Level -> " + fm.Level);
            }
            catch (Exception e) { MelonLogger.Error("SetLevel: " + e.Message); }
        }

        // ---------- Spieler ----------

        // Die Spielfigur laeuft ueber GameCreator, nicht ueber SimplePlayerController (der ist ungenutzt).
        static void FindPlayer()
        {
            try
            {
                var all = Resources.FindObjectsOfTypeAll<Character>();
                for (int i = 0; i < all.Length; i++)
                {
                    var c = all[i];
                    if (c == null) continue;
                    if (c.gameObject == null || !c.gameObject.scene.IsValid()) continue; // Prefabs ueberspringen
                    if (!c.IsPlayer) continue;
                    _player = c;
                    _baseSpeed = c.Motion.LinearSpeed;
                    _baseCaptured = true;
                    MelonLogger.Msg("Spieler gefunden: '" + c.gameObject.name + "' Tempo " + _baseSpeed.ToString("0.00"));
                    return;
                }
            }
            catch (Exception e) { MelonLogger.Warning("Spielersuche: " + e.Message); }
        }

        // Wichtig: LinearSpeed nicht stur auf einen gemerkten Wert klemmen. Das Spiel
        // schaltet damit selbst zwischen Gehen und Rennen um - wer jeden Frame
        // drueberschreibt, killt den Sprint (die Ausdauer laeuft dann trotzdem leer).
        // Deshalb: fremde Aenderungen als neue Basis uebernehmen und nur skalieren.
        static void ApplyPlayer()
        {
            if (_player == null || !_baseCaptured) return;
            try
            {
                float cur = _player.Motion.LinearSpeed;
                if (Mathf.Abs(cur - _lastWritten) > 0.001f) _baseSpeed = cur; // Spiel hat umgeschaltet

                float target = _baseSpeed * (Cheats.SpeedBoostOn ? Cheats.MoveMult : 1f);
                if (Mathf.Abs(cur - target) > 0.001f)
                {
                    _player.Motion.LinearSpeed = target;
                    _lastWritten = target;
                }
            }
            catch { _player = null; _baseCaptured = false; }
        }

        // Waehrend das Menue offen ist, soll die Figur weder laufen noch schauen.
        static void SetPlayerControllable(bool on)
        {
            if (_player == null) return;
            try { _player.Player.IsControllable = on; }
            catch (Exception e) { MelonLogger.Warning("IsControllable: " + e.Message); }
        }

        // ---------- Loop ----------

        public override void OnUpdate()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.f8Key.wasPressedThisFrame)
                Menu.SetVisible(!Menu.Visible);

            if (Menu.Visible) Menu.HandleInput();

            if (Menu.Visible != _wasMenuOpen)
            {
                _wasMenuOpen = Menu.Visible;
                SetPlayerControllable(!Menu.Visible);
            }

            _rescanTimer -= Time.unscaledDeltaTime;
            if (_rescanTimer <= 0f)
            {
                _rescanTimer = 3f;
                if (_player == null) FindPlayer();
            }
        }

        public override void OnLateUpdate()
        {
            Menu.KeepCursorFree();
            ApplyPlayer();
        }
    }

    // ---------- Harmony-Patches ----------

    // GetCurrentToolParams darf NICHT gepatcht werden: der By-Ref-Enum-Parameter
    // DigFailReason& laesst das Il2Cpp-Trampolin mit einer NullReferenceException
    // platzen, wodurch das Graben komplett ausfaellt. Stattdessen setzen wir eine
    // Ebene tiefer an, wo nur noch Werte-Parameter uebergeben werden.
    // Local-/ServerDigAtPosition werden beim normalen Graben nie durchlaufen (im Log kam
    // keine einzige Zeile an). Der Abtrag laeuft ueber die DigOp-Struktur, und
    // ApplyOpLocally ist die letzte Station davor - danach wird gestanzt. Ausserdem
    // liegen dort nur Werte-Parameter, also kein Trampolin-Problem.
    [HarmonyPatch(typeof(DiggerController), "ApplyOpLocally")]
    public static class P_ApplyOp
    {
        static bool _logged;

        public static void Prefix(ref DiggerController.DigOp o)
        {
            if (!Cheats.ToolsOn) return;
            try
            {
                // opacity bleibt unangetastet: der Wert ist auf 0..1 begrenzt und liegt
                // bereits bei 1.00, das Material wird pro Schlag also ohnehin komplett
                // abgetragen. Mehr "Tiefe" gibt es nur ueber einen groesseren Pinsel.
                float bs = o.size;
                o.size = bs * Cheats.SizeMult;
                if (!_logged)
                {
                    _logged = true;
                    MelonLogger.Msg("Grab-Boost: size " + bs.ToString("0.00") + " -> " + o.size.ToString("0.00"));
                }
            }
            catch (Exception e) { MelonLogger.Warning("ApplyOpLocally: " + e.Message); }
        }
    }

    // Wartezeit zwischen zwei Schlaegen -> kleiner heisst schneller.
    // Der eigentliche Abtrag haengt aber am Animations-Event des Werkzeugs. Wird die
    // Wartezeit kuerzer als die Animation, kommt das Event nie - genau deshalb ging
    // ueber x3.5 nichts mehr. Also die Animation im gleichen Mass mitbeschleunigen.
    [HarmonyPatch(typeof(T_Tool), "ComputeDelay")]
    public static class P_Delay
    {
        static bool _logged;

        public static void Postfix(T_Tool __instance, ref float __result)
        {
            if (Cheats.SpeedMult <= 0f) return;
            float mult = Cheats.ToolsOn ? Cheats.SpeedMult : 1f;

            try
            {
                var anim = __instance.viewmodelAnimator;
                if (anim != null) anim.speed = mult;
            }
            catch { }

            if (!Cheats.ToolsOn) return;
            float b = __result;
            __result = b / mult;
            if (!_logged)
            {
                _logged = true;
                MelonLogger.Msg("Tempo-Boost aktiv: Wartezeit " + b.ToString("0.000") + " -> " + __result.ToString("0.000"));
            }
        }
    }

    // ---------- Behaelter-Kapazitaet ----------
    // T_Bag (Rucksack) erbt TotalCapacity von ItemContainerBase, die anderen
    // ueberschreiben es jeweils selbst - deshalb vier getrennte Patches.
    public static class CapBoost
    {
        public static void Apply(string tag, ref bool logged, ref int result)
        {
            if (Cheats.CapMult <= 1f) return;
            int b = result;
            result = Mathf.RoundToInt(b * Cheats.CapMult);
            if (!logged)
            {
                logged = true;
                MelonLogger.Msg("Kapazitaet (" + tag + "): " + b + " -> " + result);
            }
        }
    }

    // Der Rucksack hat eine eigene Eigenschaft. ItemContainerBase.TotalCapacity zu
    // patchen brachte nur NullReferenceExceptions im Il2Cpp-Trampolin und wirkte nie.
    [HarmonyPatch(typeof(T_Bag), "get_MaxCapacity")]
    public static class P_CapBag
    {
        static bool _logged;
        public static void Postfix(ref int __result) { CapBoost.Apply("Rucksack", ref _logged, ref __result); }
    }

    [HarmonyPatch(typeof(T_Truck), "get_TotalCapacity")]
    public static class P_CapTruck
    {
        static bool _logged;
        public static void Postfix(ref int __result) { CapBoost.Apply("LKW", ref _logged, ref __result); }
    }

    [HarmonyPatch(typeof(T_Sack), "get_TotalCapacity")]
    public static class P_CapSack
    {
        static bool _logged;
        public static void Postfix(ref int __result) { CapBoost.Apply("Sack", ref _logged, ref __result); }
    }

    [HarmonyPatch(typeof(T_MinerVehicle), "get_TotalCapacity")]
    public static class P_CapMiner
    {
        static bool _logged;
        public static void Postfix(ref int __result) { CapBoost.Apply("Fahrzeug", ref _logged, ref __result); }
    }

    // Kein versehentliches Graben, waehrend im Menue geklickt wird.
    [HarmonyPatch(typeof(T_Tool), "OnUse")]
    public static class P_NoUse { public static bool Prefix() { return !Menu.Visible; } }

    [HarmonyPatch(typeof(T_Tool), "OnSecondUse")]
    public static class P_NoUse2 { public static bool Prefix() { return !Menu.Visible; } }

    // Kamera einfrieren, solange das Menue offen ist.
    [HarmonyPatch(typeof(ShotSystemFirstPerson), "OnUpdate")]
    public static class P_CamFP { public static bool Prefix() { return !Menu.Visible; } }

    [HarmonyPatch(typeof(ShotSystemThirdPerson), "OnUpdate")]
    public static class P_CamTP { public static bool Prefix() { return !Menu.Visible; } }

    // Verbraucht keine Ausdauer mehr: der Aufruf, der CmdConsumeStamina ausloest, wird uebersprungen.
    [HarmonyPatch(typeof(PlayerProgressManager), "NotifyLocalToolUsed")]
    public static class P_Stamina
    {
        public static bool Prefix() { return !Cheats.InfiniteStamina; }
    }

    // Kein Tempo-Malus durch niedrige Ausdauer.
    [HarmonyPatch(typeof(PlayerProgressManager), "GetLocalStaminaSpeedMultiplier")]
    public static class P_StaminaSpeed
    {
        public static void Postfix(ref float __result) { if (Cheats.InfiniteStamina) __result = 1f; }
    }
}


