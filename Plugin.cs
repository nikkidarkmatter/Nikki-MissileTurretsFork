using System;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using LethalLib.Modules;
using UnityEngine;
using NetworkPrefabs = LethalLib.Modules.NetworkPrefabs;

namespace MissileTurret
{
    [BepInPlugin("Finnerex.MissileTurret", "MissileTurret", "1.3.9")]
    [BepInDependency(LethalLib.Plugin.ModGUID)] 
    public class Plugin : BaseUnityPlugin
    {    
        public static IndoorMapHazardType MissileTurretMapType;
        public static GameObject MissileTurretPrefab;
        public static GameObject MissilePrefab;

        public static GameObject VanillaTurretPrefab;

        public static ManualLogSource TheLogger;
        
        // Configs
        public int MaxTurrets;
        public int MinTurrets;
        public static AnimationCurve curve;

        private void Awake()
        {
            TheLogger = Logger;
            
            Logger.LogInfo("Missile Turret Loading???");

            // Configs
            Configure();

            // Harmony patch
            Patch();

            // fuh real inniting
                
            string modPath = Path.GetDirectoryName(Info.Location);
            AssetBundle bundle = AssetBundle.LoadFromFile(Path.Combine(modPath, "missileturretassetbundle"));

            if (bundle == null)
            {
                Logger.LogError("Failed to load assets");
                return;
            }
            
            MissileTurretPrefab = bundle.LoadAsset<GameObject>("MissileTurret");
            MissilePrefab = bundle.LoadAsset<GameObject>("Missile");

            // initialize the prefabs
            MissileTurretAI ai = MissileTurretPrefab.AddComponent<MissileTurretAI>();
            
            ai.rod = MissileTurretPrefab.transform.Find("missileTurret/Mount/Rod");
            ai.rail = ai.rod.Find("Rod.001");
            ai.missile = ai.rail.Find("Cylinder").gameObject;
            
            ai.acquireTargetAudio = ai.rod.GetComponent<AudioSource>();
            ai.disableAudio = ai.rod.Find("DisableSound").GetComponent<AudioSource>();
            ai.enableAudio = ai.rod.Find("EnableSound").GetComponent<AudioSource>();
            ai.laser = ai.rod.Find("LaserLight").gameObject;

            
            MissilePrefab.AddComponent<MissileAI>();
            
            Utilities.FixMixerGroups(MissileTurretPrefab);
            Utilities.FixMixerGroups(MissilePrefab);
            
            NetworkPrefabs.RegisterNetworkPrefab(MissileTurretPrefab);
            NetworkPrefabs.RegisterNetworkPrefab(MissilePrefab);


            if (MinTurrets >= MaxTurrets)
            {
                curve = new AnimationCurve(new Keyframe(0, MinTurrets, 0f, 0f),
                new Keyframe(1, MaxTurrets, 0f, 0f));
            }   // Added in case MinTurrets and MaxTurrets are equal to force it to honor it instead of generating a weird curve
            else
            {
                curve = new AnimationCurve(new Keyframe(0, MinTurrets, 0.267f, 0.267f, 0, 0.246f),
                new Keyframe(1, MaxTurrets, 61, 61, 0.015f * MaxTurrets, 0));
            }   // Old spawn curve takes over elsewise

            SpawnableMapObject missileTurretMapObj = new()
            {
                prefabToSpawn = MissileTurretPrefab,
                spawnFacingAwayFromWall = true,
                numberToSpawn = curve
            };

            MapObjects.RegisterMapObject(missileTurretMapObj, Levels.LevelTypes.All, static _ => curve);
            MapObjects.RegisteredMapObject registeredMapObject = MapObjects.mapObjects.Find(static x => x.indoorMapHazardType != null
                && x.indoorMapHazardType.prefabToSpawn == MissileTurretPrefab);
            if (registeredMapObject != null)
                MissileTurretMapType = registeredMapObject.indoorMapHazardType;

            Logger.LogInfo("Missile Turret Loaded!!!");

        }

        private void Patch()
        {
            Harmony harmony = new Harmony("Finnerex.MissileTurret");
            harmony.PatchAll(typeof(Patch_StartOfRoundStart));
            harmony.PatchAll(typeof(Patch_SpawnMapObjects));
        }

        [HarmonyPatch(typeof(StartOfRound), nameof(StartOfRound.Start))]
        [HarmonyPriority(Priority.Low)]
        public static class Patch_StartOfRoundStart
        {
            static void Postfix(SelectableLevel[] ___levels)
            {
                if (___levels == null || ___levels.Length == 0)
                    return;

                SelectableLevel experimentationLevel = ___levels[0];
                if (experimentationLevel != null && experimentationLevel.indoorMapHazards?.Length > 0)
                {
                    IndoorMapHazard turretMapHazard = Array.Find(experimentationLevel.indoorMapHazards, static mapHazard => mapHazard != null
                        && mapHazard.hazardType != null && string.Equals(mapHazard.hazardType.name, "Turrets", StringComparison.Ordinal));
                    if (turretMapHazard != null && turretMapHazard.hazardType.prefabToSpawn != null)
                    {
                        // Cache prefab for vanilla Turret
                        VanillaTurretPrefab = turretMapHazard.hazardType.prefabToSpawn;
                    }
                }
            }
        }

        [HarmonyPatch(typeof(RoundManager), nameof(RoundManager.SpawnMapObjects))]
        [HarmonyPriority(Priority.Low)]
        public static class Patch_SpawnMapObjects
        {
            static void Prefix()
            {
                RandomMapObject[] array = FindObjectsByType<RandomMapObject>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);

                foreach (RandomMapObject randomMapObject in array)
                {
                    // if it doesn't contain anything, skip
                    if (randomMapObject == null || randomMapObject.spawnablePrefabs == null || randomMapObject.spawnablePrefabs.Count == 0)
                    {
                        continue;
                    }

                    // if it doesn't contain MissileTurret, skip
                    if (!randomMapObject.spawnablePrefabs.Contains(MissileTurretPrefab))
                    {
                        continue;
                    }
                    // if it contains vanilla TurretContainer, skip
                    if (randomMapObject.spawnablePrefabs.Contains(VanillaTurretPrefab))
                    {
                        continue;
                    }
                    // if it has MissileTurret and doesn't contain TurretContainer, remove MissileTurret
                    else
                    {
                        randomMapObject.spawnablePrefabs.RemoveAll(static x => x == MissileTurretPrefab);
                    }
                    // A missile turret has fallen into a vent in Lego City
                    // Quick, build the rescue patcher
                    // https://media.tenor.com/x5XHcKYpO3wAAAPo/hey-a-man-has-fallen-into-a-river-in-lego-city.mp4
                }
            }
        }

        private void Configure()
        {
            // Disable saving config after a call to 'Bind()' is made.
            Config.SaveOnConfigSet = false;
            
            MaxTurrets = Config.Bind<int>(new ConfigDefinition("Spawn Options", "Max Turrets"), 6,
                new ConfigDescription("Maximum number of turrets that can be spawned")).Value;
            MinTurrets = Config.Bind<int>(new ConfigDefinition("Spawn Options", "Min Turrets"), 0,
                new ConfigDescription("Minimum number of turrets that can be spawned")).Value;
            
            
            MissileAI.MaxSpeed = Config.Bind<float>(new ConfigDefinition("Missile Options", "Max Speed"), 0.7f,
                new ConfigDescription("Maximum speed of a missile")).Value * 100;
            MissileAI.MaxTurnSpeed = Config.Bind<float>(new ConfigDefinition("Missile Options", "Turn Rate"), 0.6f,
                new ConfigDescription("How fast the missile can turn")).Value;
            MissileAI.Acceleration = Config.Bind<float>(new ConfigDefinition("Missile Options", "Acceleration"), 0.6f,
                new ConfigDescription("Acceleration of the missile")).Value * 100;
            
            MissileAI.KillRange = Config.Bind<float>(new ConfigDefinition("Missile Options", "Explosive Kill Range"), 2f,
                new ConfigDescription("Distance from explosion to kill")).Value;
            MissileAI.DamageRange = Config.Bind<float>(new ConfigDefinition("Missile Options", "Explosive Damage Range"), 5f,
                new ConfigDescription("Distance from explosion to damage")).Value;
            
            
            MissileTurretAI.RotationRange = Config.Bind<float>(
                new ConfigDefinition("Missile Turret Options", "Rotation Range"),45f,
                new ConfigDescription("The angle the turret\'s search is restricted to in degrees left & right")).Value;
            
            MissileTurretAI.RotationSpeed = Config.Bind<float>(
                new ConfigDefinition("Missile Turret Options", "Rotation Rate"), 0.25f,
                new ConfigDescription("The speed at which the turret rotates")).Value * 100;
            
            MissileTurretAI.ReloadTimeSeconds = Config.Bind<float>(
                new ConfigDefinition("Missile Turret Options", "Reload Time"), 6f,
                new ConfigDescription("The time it takes for the turret to reload in seconds")).Value;
            
            MissileTurretAI.ChargeTimeSeconds = Config.Bind<float>(
                new ConfigDefinition("Missile Turret Options", "Charge Time"), 0.5f,
                new ConfigDescription("The time it takes for the turret to shoot at a target in seconds")).Value;

            // Remove old config settings.
            Config.OrphanedEntries.Clear();

            // Re-enable saving and save config.
            Config.SaveOnConfigSet = true;
            Config.Save();
        }
    }
}
