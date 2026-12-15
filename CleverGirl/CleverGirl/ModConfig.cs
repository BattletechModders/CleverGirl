
using System.Collections.Generic;

namespace CleverGirl {

    public class ModConfig {

        public bool Debug = false;
        public bool Trace = false;
        public bool Profile = false;

        public bool UseCBTBEMelee = false;

        public class DecisionWeights {
            public float FriendlyDamageMulti = 2.0f;

            public float PunchbotDamageMulti = 2.0f;

            public float OneShotMinimumToHit = 0.4f;
        }

        public int SimplifiedAmmoModeSelectionThreshold = 50;
        public bool AttemptReducingOverheatSolutions = false;
        public DecisionWeights Weights = new DecisionWeights();
        public List<string> BlockedDlls = new List<string>();
        public List<string> RestrictFiringModeToFlyingTargets = new List<string>();
        public string NoMeleeWeaponCategory = "NeverMelee";
        public float PrioritizeArtilleryDamageRatio = 0.3f;
        public void LogConfig() {
            Mod.Log.Info?.Log("=== MOD CONFIG BEGIN ===");
            Mod.Log.Info?.Log($" LOGGING -- Debug:{this.Debug} Trace:{this.Trace}");
            Mod.Log.Info?.Log($" CBTBEMelee: {this.UseCBTBEMelee}");
            Mod.Log.Info?.Log($" SimplifiedAmmoModeSelectionThreshold: {this.SimplifiedAmmoModeSelectionThreshold}");
            Mod.Log.Info?.Log($" AttemptReducingOverheatSolutions: {this.AttemptReducingOverheatSolutions}");
            Mod.Log.Info?.Log($" RestrictToFlyingTargetsFiringModes: {string.Join(", ", RestrictFiringModeToFlyingTargets)}");
            Mod.Log.Info?.Log($" NoMeleeWeaponCategory: {NoMeleeWeaponCategory}");
            Mod.Log.Info?.Log($" PrioritizeArtilleryDamageRatio: {PrioritizeArtilleryDamageRatio}");
            Mod.Log.Info?.Log("");
            Mod.Log.Info?.Log("--- Decision Weights ---");
            Mod.Log.Info?.Log($" FriendlyDamageMulti: {this.Weights.FriendlyDamageMulti}");
            Mod.Log.Info?.Log($" PunchbotDamageMulti: {this.Weights.PunchbotDamageMulti}");
            Mod.Log.Info?.Log($" OneShotMinimumToHit: {this.Weights.OneShotMinimumToHit}");
            Mod.Log.Info?.Log("=== MOD CONFIG END ===");
        }

        public override string ToString() {
            return $"Logging - Debug:{Debug}  Trace:{Trace}";
        }
    }
}
