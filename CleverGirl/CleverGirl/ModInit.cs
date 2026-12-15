using CustAmmoCategories;
using HBS.Logging;
using IRBTModUtils.CustomInfluenceMap;
using ModTek.Public;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;

namespace CleverGirl
{

    public class Mod
    {

        public const string HarmonyPackage = "us.frostraptor.CleverGirl";

        public static NullableLogger Log = NullableLogger.GetLogger("CleverGirl", NullableLogger.TraceLogLevel);
        public static NullableLogger AttackEvalLog = NullableLogger.GetLogger("CleverGirl-AttackEval", NullableLogger.TraceLogLevel);
        public static NullableLogger MeleeLog = NullableLogger.GetLogger("CleverGirl-Melee", NullableLogger.TraceLogLevel);

        public static string ModDir;
        public static ModConfig Config;

        public static readonly Random Random = new();

        public static void Init(string modDirectory, string settingsJSON)
        {
            ModDir = modDirectory;
            Log.Debug?.Log($"ModDir is:{modDirectory}");
            Assembly asm = Assembly.GetExecutingAssembly();
            FileVersionInfo fvi = FileVersionInfo.GetVersionInfo(asm.Location);
            Log.Info?.Log($"Assembly version: {fvi.FileVersion}");

            try
            {
                string settingsFile = Path.Combine(modDirectory, "settings.json");
                using StreamReader reader = new(settingsFile);
                string settingsText = reader.ReadToEnd();
                Mod.Config = JsonConvert.DeserializeObject<ModConfig>(settingsText);
            }
            catch (Exception e)
            {
                Mod.Config = new ModConfig();
                Log.Warning?.Log($"Failed to read settings file!", e);
            }
            //Mod.Config.Init();
            Mod.Config.LogConfig();

            // Initialize custom components
            CustomComponents.Registry.RegisterSimpleCustomComponents(Assembly.GetExecutingAssembly());

            Harmony.CreateAndPatchAll(Assembly.GetExecutingAssembly(), HarmonyPackage);
        }

        // Invoked by ModTek once all other mods are finished loading
        public static void FinishedLoading(List<string> loadOrder)
        {
            foreach (string name in loadOrder)
            {

                if (name.Equals("IRBTModUtils", StringComparison.InvariantCultureIgnoreCase))
                {
                    InitInfluenceMapFactors();
                }

                if (name.Equals("RolePlayer", StringComparison.InvariantCultureIgnoreCase))
                {
                    InitRoleplayerLink();
                }
            }

            // Hack to disable CAC processing of AI
            CustomAmmoCategories.DisableInternalWeaponChoose = true;
        }

        private static void InitRoleplayerLink()
        {
            try
            {
                Mod.Log.Info?.Log(" -- Checking for RolePlayer Integration -- ");
                Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
                foreach (Assembly assembly in assemblies)
                {
                    if (assembly.FullName.StartsWith("RolePlayer"))
                    {
                        // Find the manager and pull it's singleton instance
                        Type managerType = assembly.GetType("RolePlayer.BehaviorVariableManager");
                        if (managerType == null)
                        {
                            Mod.Log.Warning?.Log("  Failed to find RolePlayer.BehaviorVariableManager.getBehaviourVariable - RP behavior variables will be ignored!");
                            return;
                        }

                        PropertyInfo instancePropertyType = managerType.GetProperty("Instance");
                        ModState.RolePlayerBehaviorVarManager = instancePropertyType.GetValue(null);
                        if (ModState.RolePlayerBehaviorVarManager == null)
                        {
                            Mod.Log.Warning?.Log("  Failed to get RolePlayer.BehaviorVariableManager instance!");
                            return;
                        }

                        // Find the method
                        ModState.RolePlayerGetBehaviorVar = managerType.GetMethod("getBehaviourVariable", new Type[] { typeof(AbstractActor), typeof(BehaviorVariableName) });

                        if (ModState.RolePlayerGetBehaviorVar != null)
                            Mod.Log.Info?.Log("  Successfully linked with RolePlayer");
                        else
                            Mod.Log.Warning?.Log("  Failed to find RolePlayer.BehaviorVariableManager.getBehaviourVariable - RP behavior variables will be ignored!");

                    }
                }
            }
            catch (Exception e)
            {
                Mod.Log.Error?.Log("Error trying to initialize RolePlayer link!", e);
            }
        }

        private static void InitInfluenceMapFactors()
        {
            Mod.Log.Info?.Log($"Checking for relevant types in all assemblies");
            // Record custom types from mods
            foreach (var factor in CustomFactors.GetCustomAllyFactors())
            {
                Mod.Log.Info?.Log($"Adding ally factor: {factor.GetType().FullName}");
                ModState.CustomAllyFactors.Add(factor);
            }
            foreach (var factor in CustomFactors.GetCustomHostileFactors())
            {
                Mod.Log.Info?.Log($"Adding hostile factor: {factor.GetType().FullName}");
                ModState.CustomHostileFactors.Add(factor);
            }
            foreach (var factor in CustomFactors.GetCustomPositionFactors())
            {
                Mod.Log.Info?.Log($"Adding position factor: {factor.GetType().FullName}");
                ModState.CustomPositionFactors.Add(factor);
            }

            // Record removals from mods
            foreach (var factor in CustomFactors.GetRemovedAllyFactors())
            {
                Mod.Log.Info?.Log($"Removing ally factor: {factor.GetType().FullName}");
                ModState.AllyFactorsToRemove.Add(factor);
            }
            foreach (var factor in CustomFactors.GetRemovedHostileFactors())
            {
                Mod.Log.Info?.Log($"Removing hostile factor: {factor.GetType().FullName}");
                ModState.HostileFactorsToRemove.Add(factor);
            }
            foreach (var factor in CustomFactors.GetRemovedPositionFactors())
            {
                Mod.Log.Info?.Log($"Removing position factor: {factor.GetType().FullName}");
                ModState.PositionFactorsToRemove.Add(factor);
            }

            Mod.Log.Info?.Log($" -- Done checking for influence factors");
        }

    }
}
