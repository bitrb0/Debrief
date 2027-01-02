using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using Debrief.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Debrief
{
    /// <summary>
    /// The only place that knows anything about Nuclear Option's own code (with GameBridge.World.cs, which has the map in it). Every game class is looked up by name when the
    /// game starts, so the mod builds without the game and a renamed class switches off one feature instead of crashing.
    /// Names were checked against the game's files on 2026-12-26 (Unity 6000.3.28). Report() lists which ones were found,
    /// so a game update that breaks something shows up in the log.
    /// </summary>
    internal static partial class GameBridge
    {
        private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        private static readonly Dictionary<string, Type> types = new Dictionary<string, Type>();
        private static readonly Dictionary<(Type, string), MemberInfo> members = new Dictionary<(Type, string), MemberInfo>();
        private static readonly List<string> report = new List<string>();
        private static Type unit, registry, aircraft, missile, ship, vehicle, building, scenery, rotor, definition, cameras, missions, game, datum, cursor, exposure, level, part, fire, mapSettings, sound, rewired, hardpoint, mountedMissile, weapon, mount, encyclopedia, assets, bullets, probes, network, loader, pilot;

        /// <summary>True when there is enough of the game to record with.</summary>
        public static bool CanRecord { get; private set; }

        public static void Init()
        {
            Assembly code = null;
            foreach (var a in AppDomain.CurrentDomain.GetAssemblies()) if (a.GetName().Name == "Assembly-CSharp") code = a;
            if (code == null) { report.Add("MISSING  the game's own code (Assembly-CSharp)"); return; }
            Type[] all;
            try { all = code.GetTypes(); }
            catch (ReflectionTypeLoadException e) { all = Array.FindAll(e.Types, t => t != null); }
            foreach (var t in all)
                if (!t.IsNested && (!types.ContainsKey(t.Name) || string.IsNullOrEmpty(t.Namespace))) types[t.Name] = t;

            unit = Need("Unit", "transform"); registry = Need("UnitRegistry", "allUnits"); aircraft = Need("Aircraft", "gearDeployed", "Player");
            missile = Need("Missile", "ownerID", "targetID"); ship = Need("Ship"); vehicle = Need("GroundVehicle"); building = Need("Building"); scenery = Need("Scenery"); rotor = Need("RotorShaft");
            definition = Need("UnitDefinition", "jsonKey", "unitName", "code", "length"); cameras = Need("CameraStateManager", "i", "mainCamera", "cockpitCamRender");
            missions = Need("MissionManager", "IsRunning", "CurrentMission"); game = Need("GameManager", "gameState"); datum = Need("Datum", "originPosition"); cursor = Need("CursorManager", "Refresh");
            exposure = Need("ExposureController", "UpdateExposure"); level = Need("LevelInfo", "i", "sun", "timeOfDay", "conditions", "cloudHeight", "volumetricCloudOffset", "windTurbulence", "windSpeed", "moonPhase", "timeFactor");
            if (cameras != null) foreach (var n in new[] { "CheckOriginShift", "cameraMode", "sunObject", "moonObject" }) Note("CameraStateManager." + n, Member(cameras, n) != null);
            part = Need("UnitPart", "damageMaterial", "hitPoints", "parentUnit", "disintegrateObjects", "disintegrationEffects");
            foreach (var n in new[] { "InvokeDamage", "Break", "UnitPart_OnParentDetach", "SpawnFragments" }) Note("UnitPart." + n, MethodOf("UnitPart", n) != null);
            fire = Need("DamageParticles", "systemBehaviours", "fireLight", "fireLifetime", "orientUpward", "stopWhenParentCulled", "Awake"); if (level != null) Note("LevelInfo.windVelocity", Member(level, "windVelocity") != null); mapSettings = Need("MapSettings", "MapImage", "MapSize", "RoadNetwork"); Need("RoadNetworkSO", "RoadNetwork"); Need("RoadNetwork", "roads"); Need("Road", "points"); Need("PhysicsLayers", "StaticsMask"); if (level != null) Note("LevelInfo.LoadedMapSettings", Member(level, "LoadedMapSettings") != null);
            if (definition != null) foreach (var n in new[] { "mapIcon", "mapOrient", "mapIconSize", "width", "height", "spawnOffset" }) Note("UnitDefinition." + n, Member(definition, n) != null);
            sound = Need("SoundManager", "i", "EffectsMixer", "HeavyEffectsMixer"); Need("ExplosionAudio", "explosionSounds"); Need("AudioMixerVolume"); Note("AudioMixerVolume.SetEffectsAudioFilterStrength", MethodOf("AudioMixerVolume", "SetEffectsAudioFilterStrength") != null);
            Need("Turbojet", "turbineSpoolAudio", "turbineIntakeAudio", "exteriorSpoolSound", "turbineAudioBasePitch", "turbineAudioPitchRange", "turbineAudioVolume"); Need("Turbofan", "turbineSpoolAudio", "turbineIntakeAudio", "exteriorSpoolSound", "turbineAudioBasePitch", "turbineAudioPitchRange", "turbineAudioVolume");
            Need("DuctedFan", "fanSource", "exteriorSound", "unthrottledVolume", "throttledVolume", "pitch"); Need("Gun", "fireSounds", "fireStart", "fireSustained", "fireEnd", "volume", "pitch", "pitchVariation", "fireRate");
            if (unit != null) foreach (var n in new[] { "partLookup", "unitState" }) Note("Unit." + n, Member(unit, n) != null);
            if (aircraft != null) foreach (var n in new[] { "cockpitRenderers", "exteriorRenderers", "distantAudio", "useDirectionalAudio", "turbineAirAudio", "turbineAirExteriorSound", "intakeAirAudio", "intakeAirDistantAudio", "exhaustAirMaxAudio", "exhaustAirMinAudio", "exhaustAirDistantAudio", "turbineAirBasePitch", "turbineAirPitchRange", "flightSoundVolume" }) Note("Aircraft." + n, Member(aircraft, n) != null);
            if (definition != null) Note("UnitDefinition.unitPrefab", Member(definition, "unitPrefab") != null);
            if (aircraft != null) foreach (var n in new[] { "GetInputs", "weaponManager" }) Note("Aircraft." + n, Member(aircraft, n) != null);
            Need("LandingGear", "gearHinge", "hingeFoldMotion", "hingeBaseAngles", "foldDegrees", "foldSpeed", "strutRotationTransform", "strutRotation", "unsprung", "gearDoors", "movingParts");
            if (rotor != null) foreach (var n in new[] { "hubRotator", "rotorHinges", "rotorSource", "exteriorSound", "volume", "pitch" }) Note("RotorShaft." + n, Member(rotor, n) != null);
            Need("SwashRotor", "segments"); Need("PropFan", "props", "source", "exteriorSound", "volumeBase", "rpmVolumePortion", "pitchMultiplier", "rpmPitchPortion"); Need("ConstantSpeedProp", "hubVisible", "propDisc", "propDiscMeshes", "blades", "propAudio", "exteriorSound", "volumeBase", "pitchBase", "rpmModifyVolume", "rpmModifyPitch");
            Need("ControlSurface", "visibleMesh", "pitchRange", "rollRange", "yawRange", "servoSpeed", "flap", "splitUpper", "splitLower", "maxSplit", "yawSplitFactor");
            Need("JetNozzle", "afterburners", "heatHaze"); Need("TurbineEngine", "heatHazeParticles", "volume"); Need("VaporEffect", "emitters");
            Need("TrailEmitter", "trailSystem", "emitTransform", "emitDelay", "emitLifetime", "segmentLength", "opacity", "opacityVariation", "scaleVariation");
            Need("VaporEmitter", "particles", "alphaThresholdVelocity", "localSpace", "transonic", "contrail", "emitFrequency", "emitTransforms");
            if (missile != null) foreach (var n in new[] { "motors", "foldingFins", "warhead", "flightSound", "basePitch", "pitchRange", "maxPitchSpeed" }) Note("Missile." + n, Member(missile, n) != null);
            Need("ControlInputs", "pitch", "roll", "yaw", "throttle", "brake", "customAxis1");
            Need("WeaponManager", "hardpointSets", "targetList"); Need("HardpointSet", "hardpoints", "dimensions"); mountedMissile = Need("MountedMissile", "bayDoors", "doorOpenDuration", "railDelay", "railLength", "railSpeed", "railDirection", "rotaryTransform", "rotaryDegrees", "rotarySpeed", "rotaryDelay", "info"); Need("BayDoor", "hingeAngle", "openSpeed", "closeSpeed", "openTimer"); Need("CargoRamp", "rampState", "rampPart", "hingeAnchor", "struts", "rampLightingRenderers"); hardpoint = Need("Hardpoint", "bayDoors", "doorOpenDuration", "mount", "spawnedPrefab", "transform"); Note("Hardpoint.ShowPylon", MethodOf("Hardpoint", "ShowPylon") != null); weapon = Need("Weapon");
            mount = Need("WeaponMount", "jsonKey", "prefab", "Cargo"); encyclopedia = Need("Encyclopedia", "WeaponLookup"); assets = Need("GameAssets", "i", "tracer", "sonicBoom", "splash_large", "rotorStrike_water"); Need("WaterManager"); Note("WaterManager.GetPositionOnWater", MethodOf("WaterManager", "GetPositionOnWater") != null); Note("WaterManager.GetWaterBlocks", MethodOf("WaterManager", "GetWaterBlocks") != null); Need("RandomSound", "source", "clips", "oneShotClips");
            bullets = Need("BulletSim", "bullets", "owner"); Note("BulletSim.AddBullet", MethodOf("BulletSim", "AddBullet") != null); probes = Need("ReflectionProbeManager", "i", "UpdateReflectionProbe");
            Need("MountedJATO", "fired", "burnTime", "ignitionDelay", "particleSystems", "audioSource"); Note("MountedJATO.Fire", MethodOf("MountedJATO", "Fire") != null); Need("IRFlare", "burnTime", "drag", "flareParticles", "smokeParticles", "emitFrequency", "minSpeed", "flareLight"); Note("IRFlare.LaunchFlare", MethodOf("IRFlare", "LaunchFlare") != null); Need("FlareEjector", "flarePrefab");
            pilot = Need("PilotDismounted", "animator"); Need("Parachute", "canopy", "lines", "maxRadius", "lineSlackLength", "openRate", "chuteScaleVertical", "chuteScaleHorizontal", "wrinkleStrength", "parachuteRenderer"); Need("EjectionSeat", "ejectParticles", "duration"); Need("CargoDeploymentSystem", "listParachutes", "liftingFrame", "baseFrameDimensions", "chuteDelay"); Need("Container", "parachuteSystem");
            if (vehicle != null) Note("GroundVehicle.wreckage", Member(vehicle, "wreckage") != null); if (missile != null) Note("Warhead.fizzleEffect", missile.GetNestedType("Warhead", Any)?.GetField("fizzleEffect", Any) != null);
            rewired = Type.GetType("Rewired.ReInput, Rewired_Core"); Note("Rewired.ReInput.controllers", rewired != null && Member(rewired, "controllers") != null);
            if (unit != null) foreach (var n in new[] { "disabled", "unitName", "definition", "persistentID", "NetworkHQ" }) Note("Unit." + n, Member(unit, n) != null);
            network = Need("NetworkManagerNuclearOption", "i", "IsLoadingScene"); loader = Need("MapLoader", "i", "CurrentDetails"); Need("MapDetails", "JsonKey"); Need("MissionGroup", "AllGroups"); Need("MissionKey", "Name"); Need("Mission", "MapKey"); Need("MapKey", "Path"); Need("MapDetails", "JsonKey"); Need("NewMissionConfig");
            foreach (var (t, m) in new[] { ("MissionGroup", "Init"), ("MissionSaveLoad", "TryLoad"), ("MissionManager", "SetMission"), ("MissionManager", "NewMission"), ("MapLoader", "TryResolveKey"), ("NewMissionConfig", "DefaultMission"), ("NetworkManagerNuclearOption", "StartHost"), ("NetworkManagerNuclearOption", "Stop") }) Note(t + "." + m + "()", MethodOf(t, m) != null);
            Note("HostOptions()", NewHost() != null); if (game != null) Note("GameManager.eventSystem", Member(game, "eventSystem") != null);
            Need("Turbojet", "vectoringTransforms", "thrustVectoring", "thrustVectoringGain", "thrustVectoringMaxAirspeed"); Need("Turbofan", "vectoringTransforms", "thrustVectoring", "thrustVectoringGain", "thrustVectoringMaxAirspeed");
            Need("SwivelDuctSystem", "bearings", "movingPanels", "thrustDoors", "swivelSpeed", "thrustDoorSpeed"); Need("DuctedThrustSystem", "swivelTransforms", "swivelLimit", "minSpeedForForward", "intakeDoors", "intakeDoorSpeedThreshold");
            // Suspension, engines of vehicles and ships, and the sounds in the pilot's seat (0.7.8).
            Need("LandingGear", "bumpStop", "castPoint", "suspensionTravel", "joints"); Need("GroundVehicle", "parachuteSystem", "engineIdleSound", "engineDriveSound", "engineMinPitch", "engineMaxPitch", "enginePitchMult", "topSpeedOnroad");
            Need("ShipPropulsion", "engineSound", "thrustSound"); Need("Ship", "waterSounds", "hullSounds"); Need("Aircraft", "scrapeSound", "turbineAirInteriorSound"); Need("CameraStateManager", "windNoiseExternal");
            Need("Turbojet", "interiorSpoolSound"); Need("Turbofan", "interiorSpoolSound"); foreach (var n in new[] { "DuctedFan", "PropFan", "RotorShaft", "ConstantSpeedProp" }) Need(n, "interiorSound");
            Need("LandingGear", "wheels", "wheelRadius", "steering", "steeringLock", "steeringSpeed"); Need("GroundVehicle", "wheels", "wheelRadius"); Need("Cockpit", "joysticks", "throttles"); Need("Pilot", "skinnedMeshRenderer");
            Need("PlayerSettings", "defaultFoV", "hudColorR", "hudColorG", "hudColorB"); Need("TreeRenderer", "PositionData", "mesh"); if (unit != null) Note("Unit.cockpitViewPoint", Member(unit, "cockpitViewPoint") != null); Need("WeaponInfo", "shortName", "weaponName"); if (mount != null) Note("WeaponMount.info", Member(mount, "info") != null);
            // The target camera, canopies that open, and what the cockpit screen says about heat and weight (0.8.0).
            Need("GameAssets", "targetCam", "targetScreenCanvas"); Need("TargetCam", "camMountForward", "camMountRear"); Need("TargetScreenUI", "typeText", "pilotText", "distance", "heading", "altitude", "rel_altitude", "speed", "rel_speed", "noLock", "magText", "modeText", "bearingText", "gridText", "bearingImg", "targetLockBox", "bottomLeft", "targetBoxSprite", "friendlyBoxSprite", "gunCCIPDisplay", "aimingBoxBgd", "aimingBoxImg", "aimingDotImg");
            Need("Canopy", "canopyHinges", "openSpeed"); Need("DynamicMap", "i", "gridLabels"); Need("GridLabels"); Note("GridLabels.GetGridPosition", MethodOf("GridLabels", "GetGridPosition") != null); Need("ColorTheme", "HudUnitFriendly", "HudUnitHostile");
            foreach (var n in new[] { "DistanceReading", "WeightReading", "PowerToWeightReading" }) Note("UnitConverter." + n, MethodOf("UnitConverter", n) != null); if (level != null) Note("LevelInfo.GetAmbientLight", Member(level, "GetAmbientLight") != null);
            // Air brakes and wings that swing (0.10.0).
            Need("Airbrake", "transforms", "maxAngle", "openSpeed", "deployWithReverseThrust"); var swing = Need("SwingWingController", "rotators", "lockingControlSurfaces", "axisRemapLower", "axisRemapUpper");
            foreach (var n in new[] { "part", "anchor", "counterRotators", "minAngle", "maxAngle", "rotationSpeed" }) Note("SwingWingController.RotatorInput." + n, swing?.GetNestedType("RotatorInput", Any)?.GetField(n, Any) != null);
            Need("FoldingWing", "part", "anchor", "minAngle", "maxAngle", "rotationSpeed");   // the Q-4D (0.15.1)
            // What the voice in the cockpit goes by (0.9.3).
            Need("AoADisplay", "hornThreshold", "velocityThreshold", "stallHorn", "stallVoice"); Need("SpeedGauge", "overspeedVoice"); Need("GearIndicator", "raiseGearVoice", "lowerGearVoice"); Need("PhysicalFuelGauge", "warnThreshold", "lowFuelClip"); Need("AircraftParameters", "physicalHUDExtras", "takeoffSpeed", "aircraftName");
            Need("Turbojet", "criticalParts", "damageThreshold", "failureMessageAudio"); Need("TurbineEngine", "criticalParts", "criticalDamageThreshold", "failureMessageAudio"); Need("DuctedFan", "criticalParts", "criticalDamageThreshold", "failureMessageAudio"); Need("Turbofan", "criticalParts", "failureMessageAudio"); Need("PropFan", "part", "failureMessageAudio"); Need("RotorShaft", "failureMessageAudio");
            Need("ColorableMount", "colorableRenderers", "skinnableRenderers"); Need("LiveryData", "Texture", "Glossiness", "Colors"); Need("WeaponManager", "liveryData"); Need("UnitPart", "mass"); Need("FuelTank", "fuelCapacity"); Need("Turbojet", "maxThrust"); Need("Turbofan", "staticThrust"); Need("JetNozzle", "IRMin", "IRMax", "afterburners"); Need("TurbineEngine", "maxPower", "IRMin", "IRMax"); Need("WeaponMount", "mass"); Need("StatusGauges", "irLevelGauge", "massValue", "twrValue");
            // Turrets, tracks, water that moves, and the game's own instruments (0.7.9).
            Need("Turret", "traverseAngle", "elevationAngle", "elevationTransform", "alignmentType", "traverseRate", "traverseRange", "elevationRate", "minElevation", "maxElevation"); Need("GroundVehicle", "tracks");
            Need("WeaponManager", "currentWeaponStation"); Need("WeaponStation", "WeaponInfo", "Ammo"); Need("WeaponInfo", "weaponIcon"); Need("FlareEjector", "ammo"); if (unit != null) Need("Aircraft", "GetFuelLevel");
            Need("AircraftParameters", "HUDExtras"); if (aircraft != null) Need("AircraftDefinition", "aircraftParameters"); Need("FlightHud", "i", "compass", "pitchCompassCenter", "waterline", "velocityVector"); Need("ThemeManager", "Active"); Note("The clock of the shaders", ShaderClock != null);
            Need("ColorTheme", "AllClear", "Warning", "Alert", "MapIconHostile"); foreach (var n in new[] { "AltitudeReading", "SpeedReading", "ClimbRateReading" }) Note("UnitConverter." + n, MethodOf("UnitConverter", n) != null); Need("Altitude", "radarAlt", "absAlt");
            Need("Climbrate", "climbRate"); Need("SpeedGauge", "airspeedDisplay", "overspeedDisplay", "overspeedThreshold"); Need("AoADisplay", "AoAText", "stallText", "hornThreshold"); Need("Bearing", "bearing"); Need("MachIndicator", "machDisplay");
            Need("GIndicators", "gForceLabel", "gMaxForceLabel"); Need("GameTime", "gameTimeValue"); Need("otherTime", "otherTimeLabel", "otherTimeValue"); Need("GearIndicator", "gearIcon", "brakeIcon", "lowerGearText", "speedLimit");
            Need("ThrottleGauge", "throttleBar", "throttleReading", "throttleReadingPivot", "throttleRegions", "afterburner", "airbrake", "throttleBoundaryPivot"); Need("FuelGauge", "fuelBar", "fuelReading", "fuelReadingPivot", "fuelPointer", "fuelLabel");
            Need("WeaponIndicator", "weaponName", "weaponAmmo", "weaponImage"); Need("CountermeasureIndicator", "counterName", "counterAmmo", "counterImage"); Need("AoAIndexer", "outline", "slowArrow", "fastArrow", "onSpeedCircle", "targetAoA", "AoARange", "hideWhenActive");
            Need("HoverIndicator", "indicatorImage", "indicatorLine", "maxSpeed", "maxLineLength"); Need("CustomAxis1Gauge", "negativeBar", "positiveBar", "axisSplitPosition", "idleZone"); Need("Cockpit", "tacScreenUIPrefab");
            Need("TacScreen", "cam", "screenMaterial", "timeDisplay", "timeObject", "targetCamDisplay", "landingCamDisplay", "iconLayer", "scanLine", "radarCone", "displaySize", "iconPrefab", "missilePrefab");
            Need("BasicFlightInstruments", "airspeedDisplay", "altitudeDisplay", "climbRateDisplay", "headingDisplay", "horizonDisplay", "skyDisplay", "verticalSpeedIndicator", "AoAIndicator"); Need("EngineTelemetry", "thrustGauge", "rpmGauge", "throttleGauge", "statusDisplay");
            Need("StatusGauges", "fuelLevelDisplay", "throttleLevelDisplay", "massValue", "twrValue", "irLevelGauge"); Need("WeaponCMStatus", "weaponName", "weaponAmmo", "weaponImage", "flaresValue", "flaresToggleLabel", "jammerValue", "jammerValueBar", "jammerToggleImage");
            Need("SystemIcons", "flightAssistFrame", "radarFrame", "radarText", "designatorFrame"); Need("PylonIndicator", "pylonElementSets"); Need("Missile", "info");
            // Warnings in the cockpit (0.8.3).
            Need("SoundManager", "RadarWarningMixer", "MissileAlertMixer", "InterfaceMixer"); Need("CockpitWarningLights", "lightRenderers", "terrainWarningRenderer"); Need("Radar", "RadarParameters", "checkInterval", "radarCone"); Need("RadarParams", "maxRange", "maxSignal", "minSignal"); Need("VaporEmitter", "opacity"); if (aircraft != null) Note("Aircraft.RCS", Member(aircraft, "RCS") != null);
            foreach (var n in new[] { "ARHSeeker", "SARHSeeker", "ARMSeeker", "IRSeeker", "OpticalSeeker", "OpticalSeekerCruiseMissile", "LaserSeeker" }) Need(n);
            // Nuclear explosions, burnt ground, felled trees and houses that come down (0.9.0).
            Need("MushroomCloud", "yield", "effectReferenceYield", "lensFlareIntensity", "lensFlare", "fireball", "cloud", "baseCloud", "stem", "updraft", "waterEffect", "cloudRings");
            Need("Shockwave", "yieldKilotons", "groundDecal", "waterDecal", "disruptClouds", "vaporCloud", "vaporCloudEmissiveLight", "vaporCloudEmissiveFactor", "vaporCloudAlpha", "vaporCloudDetailScale");
            Need("DecalSpawner", "decalSize", "decalMaterial", "fadeInTime", "verticalProjection", "drawBlastMap", "blastRadius"); Need("LightAnimation", "lightIntensity", "animatedLight", "intensityCurve", "colorAnimation", "lightAnchor", "verticalOffset");
            Need("TimedDeletion", "deleteDelay"); Need("GameAssets", "scorchMarkDecal"); Note("ExposureController.RegisterBrightLight", MethodOf("ExposureController", "RegisterBrightLight") != null); Need("ExposureController", "targetExposure", "colorAdjustments");
            Need("BlastManager", "i", "Texture", "Blasts"); Note("BlastManager.AddBlast", MethodOf("BlastManager", "AddBlast") != null); Note("BlastManager.ClearMap", MethodOf("BlastManager", "ClearMap") != null); Need("TreeRenderer", "treePositionBuffer"); Need("DetailRenderer", "DatumShifted");
            Note("LevelInfo.RegisterCloudExplosion", MethodOf("LevelInfo", "RegisterCloudExplosion") != null); if (level != null) Note("LevelInfo.CloudExplosions", Member(level, "CloudExplosions") != null); Need("CloudExplosion", "PositionFromDatum", "StartTime", "InitialRadius", "MaxRadius", "ExpansionDuration", "CloudLight");
            Need("MapBuilding", "destroyedPrefab", "dependentObjects", "armorProperties", "radius"); Note("MapBuilding.Destruct", MethodOf("MapBuilding", "Destruct") != null); Need("ArmorProperties", "blastArmor", "blastTolerance"); Note("Warhead.Detonate", MethodOf("Missile", "Detonate", "Warhead") != null);
            if (building != null) foreach (var n in new[] { "wreckage", "wreckageSpawn" }) Note("Building." + n, Member(building, n) != null); if (scenery != null) Note("Scenery.destroyedPrefab", Member(scenery, "destroyedPrefab") != null);
            Need("FragmentManager", "ejectionSpeed", "mainDebris", "castPoint", "mainCollapser", "fragments", "collapseDust", "mainDebrisAppearanceTime", "mainDebrisVerticalOffset", "mainDebrisRiseAmount", "toppleSpeed"); Need("ParticleEffectManager", "i", "globalParticleSystems");
            // Hangar doors, laser weapons, tires and the numbers of the guns (0.9.2).
            Need("Hangar", "doors", "doorSpeed", "waitForOpenBeforeSpawn", "clearDistance", "spawnTransform", "lights", "movingSound", "movingVolume", "pitchMin", "pitchMax", "speedPitch", "doorState"); Need("HangarDoor", "transform", "openAngle", "openPos"); Need("HangarLighting", "lightRenderer", "light", "onlyAtNight");
            Need("Laser", "beamRenderer", "color", "muzzleParticles", "hitEffectPrefab", "hitOffset", "hitTransform", "currentTargetTransform", "powerRatio", "fireStart", "fireSustained", "fireEnd", "volume", "pitch", "startPitchMultiplier", "pitchFallRate"); Need("Weapon", "currentTarget", "info");
            Need("LandingGear", "foldSound", "foldVolume", "latchSound", "latchVolume", "skidVolumeFloor", "skidPitchMult"); Need("GameAssets", "wheelRollingRoad", "wheelSlidingRoad", "wheelRollingDirt", "wheelSlidingDirt"); Need("CameraStateManager", "cockpitRattle");
            Need("WeaponInfo", "muzzleVelocity", "targetRequirements", "weaponPrefab", "airburstHeight", "boresight", "laserGuided", "missile", "bomb", "cargo", "troops", "sling"); Need("TargetRequirements", "maxRange", "minRange", "minAlignment", "minOwnerSpeed"); Need("PlayerSettings", "unitSystem"); Note("Missile.CalcRange", MethodOf("Missile", "CalcRange") != null);
            Need("CombatHUD", "MissileUI", "BoresightUI", "BombingUI", "TurretUI", "LaserGuidedUI"); Need("HUDBoresightState", "projectedPosition", "targetPosition", "boresight", "line", "hint"); Need("HUDTurretState", "hint", "boresight", "turretCrosshairPrefab"); Need("HUDTurretCrosshair", "circle", "readinessCircle", "crosshair");
            Need("HUDMissileState", "noShoot", "noEscapeMark", "maxDistImage", "minDistImage", "distSpanImage", "ladderImages", "maxRangeText", "minRangeText", "noEscapeRangeText", "targetText", "hint", "rMaxTransform", "rMinTransform", "rNETransform", "maxTargetDistTransform", "minTargetDistTransform", "targetDistSpan", "avgDistTransform", "outRangeTransform");
            Need("HUDBombingState", "alignmentBar", "dropCountdown", "ccipFallTime", "ccrpFallTime", "upperMarker", "lowerMarker", "ccipPipper", "ccipLine", "ccrpCircle"); Need("HUDLaserGuidedState", "outerCircle", "innerCircle", "noShoot", "maxRangeText", "hint", "textAnchor");
            CanRecord = unit != null && registry != null && Member(registry, "allUnits") != null;
        }

        private static Type Need(string name, params string[] parts)
        {
            types.TryGetValue(name, out var t);
            Note(name, t != null);
            if (t != null) foreach (var p in parts) Note(name + "." + p, Member(t, p) != null);
            return t;
        }

        private static void Note(string what, bool found) => report.Add((found ? "found    " : "MISSING  ") + what);
        public static int MissingCount => report.FindAll(r => r.StartsWith("MISSING")).Count;
        public static string Report()
        {
            var b = new StringBuilder("Game check: " + (report.Count - MissingCount) + " of " + report.Count + " game hooks found");
            foreach (var r in report) if (r.StartsWith("MISSING")) b.Append("\n  ").Append(r);
            return b.ToString();
        }

        // ---- reading values by name ----

        private static MemberInfo Member(Type t, string name)
        {
            if (members.TryGetValue((t, name), out var m)) return m;
            for (var c = t; c != null && m == null; c = c.BaseType)
            {
                var p = c.GetProperty(name, Any);
                if (p != null && p.CanRead && p.GetIndexParameters().Length == 0) m = p;
                if (m == null) m = c.GetField(name, Any);
                if (m == null) try { m = c.GetMethod(name, Any, null, Type.EmptyTypes, null); } catch (AmbiguousMatchException) { }
                if (m == null) foreach (var c2 in c.GetMethods(Any)) if (c2.Name == name && Array.TrueForAll(c2.GetParameters(), a => a.IsOptional)) m = c2;
            }
            return members[(t, name)] = m;
        }

        internal static object Read(Type t, object from, string name)
        {
            if (t == null) return null;
            var m = Member(t, name);
            try
            {
                if (m is PropertyInfo p) return p.GetValue(p.GetGetMethod(true).IsStatic ? null : from, null);
                if (m is FieldInfo f) return f.GetValue(f.IsStatic ? null : from);
                if (m is MethodInfo c) return c.Invoke(c.IsStatic ? null : from, Array.ConvertAll(c.GetParameters(), a => a.DefaultValue));
            }
            catch (TargetInvocationException) { }   // the game was not ready to answer
            return null;
        }

        private static void Write(Type t, object to, string name, object value)
        {
            var m = t == null ? null : Member(t, name);
            if (m is FieldInfo f) f.SetValue(f.IsStatic ? null : to, value);
            else if (m is PropertyInfo p && p.CanWrite) p.SetValue(p.GetSetMethod(true).IsStatic ? null : to, value, null);
        }

        internal static object Read(object from, string name) => IsGone(from) ? null : Read(from.GetType(), from, name);
        private static bool IsGone(object o) => o == null || o is UnityEngine.Object u && u == null;
        private static string Text(object o) => o == null ? "" : o.ToString().Trim();
        private static float Number(object o) => o is float f ? f : o is double d ? (float)d : o is int i ? i : 0f;

        // ---- the match ----

        /// <summary>False in the menus, the mission editor and the encyclopedia, which also hold units.</summary>
        public static bool InMatch { get { string s = Text(Read(game, null, "gameState")); return s == "SinglePlayer" || s == "Multiplayer"; } }
        public static bool MissionRunning => InMatch && MissionIsRunning;
        private static bool MissionIsRunning => Read(missions, null, "IsRunning") is bool b ? b : Read(missions, null, "CurrentMission") != null;
        public static object Mission => Read(missions, null, "CurrentMission");
        public static string MissionName { get { var m = Mission; return m == null ? "" : Text(Read(m, "Name") ?? Read(m, "name")); } }
        public static string MapName
        {
            get
            {
                // In someone else's match the mission itself does not say which map it is on, but the game knows which one it has loaded.
                string loaded = Text(Read(Read(Read(Read(loader, null, "i"), "CurrentDetails"), "JsonKey"), "Path")); if (loaded != "") return loaded;
                var m = Mission; var key = m == null ? null : Read(m, "MapKey");
                string path = key == null ? "" : Text(Read(key, "Path"));
                return path != "" ? path : SceneManager.GetActiveScene().name ?? "";
            }
        }
        /// <summary>Unknown counts as multiplayer: replaying freezes time, which must never happen in a shared match.</summary>
        public static bool IsMultiplayer { get { string s = Text(Read(game, null, "gameState")); return s == "" || s.IndexOf("Multi", StringComparison.OrdinalIgnoreCase) >= 0; } }

        /// <summary>The game slides the whole world around to keep numbers small. This is where the map's true origin is now.</summary>
        public static Vector3 Origin => Read(datum, null, "originPosition") is Vector3 v ? v : Vector3.zero;

        public static Vector3 Wind => Vector(Read(level, null, "i"), "windVelocity");

        // ---- time of day and weather ----

        /// <summary>How the sky is right now, or nothing when the game does not say.</summary>
        public static Core.Sky? Sky
        {
            get
            {
                var i = Read(level, null, "i"); if (IsGone(i)) return null;
                var clouds = Read(level, i, "volumetricCloudOffset") is Vector2 v ? v : Vector2.zero;
                return new Core.Sky { Hour = Value(i, "timeOfDay"), Clouds = Value(i, "conditions"), CloudHeight = Value(i, "cloudHeight"), CloudX = clouds.x, CloudZ = clouds.y, Turbulence = Value(i, "windTurbulence"), Wind = U.V(Vector(i, "windVelocity")), Moon = Read(level, i, "moonPhase") is float m ? m : float.NaN };
            }
        }

        /// <summary>Only the picture: the match itself is frozen while this is used.</summary>
        public static void SetSky(Core.Sky s)
        {
            var i = Read(level, null, "i"); if (IsGone(i)) return;
            Write(level, i, "timeOfDay", s.Hour); Write(level, i, "conditions", s.Clouds); Write(level, i, "cloudHeight", s.CloudHeight); Write(level, i, "volumetricCloudOffset", new Vector2(s.CloudX, s.CloudZ));
            Write(level, i, "windTurbulence", s.Turbulence); Write(level, i, "windVelocity", U.V(s.Wind)); Write(level, i, "windSpeed", s.Wind.Length); Write(level, i, "moonPhase", float.IsNaN(s.Moon) ? null : (object)s.Moon);
        }

        /// <summary>The sky the running mission starts with, and how many seconds pass on its clock in one second.</summary>
        public static Core.Sky? MissionSky(out float pace)
        {
            pace = 1f; var plan = Mission == null ? null : Read(Mission, "environment"); var now = Sky;
            if (plan == null || now == null) return null;
            pace = Value(Read(level, null, "i"), "timeFactor"); var s = now.Value;
            s.Hour = Value(plan, "timeOfDay"); s.Clouds = Value(plan, "weatherIntensity"); s.CloudHeight = Value(plan, "cloudAltitude");
            return s;
        }

        // ---- starting a mission to watch a replay in ----

        public static bool InMenu => Text(Read(game, null, "gameState")) == "Menu" && !Loading;
        public static bool Loading => Read(network, null, "IsLoadingScene") is bool b && b;

        // ---- the pilot's view, and the trees ----

        /// <summary>The field of view of the game's cockpit camera, as the player set it.</summary>
        public static float CockpitLens { get { types.TryGetValue("PlayerSettings", out var t); float v = t != null ? Number(Read(t, null, "defaultFoV")) : 0f; return v > 20f && v < 120f ? v : 60f; } }

        /// <summary>The color that the player chose for the game's head-up display.</summary>
        public static Color HudColor
        {
            get
            {
                if (!types.TryGetValue("PlayerSettings", out var t)) return new Color(0.2f, 1f, 0.3f, 0.95f);
                float C(string n) => Mathf.Clamp01(Number(Read(t, null, n)) / 255f); var c = new Color(C("hudColorR"), C("hudColorG"), C("hudColorB"), 0.95f);
                return c.r + c.g + c.b < 0.3f || float.IsNaN(c.r + c.g + c.b) ? new Color(0.2f, 1f, 0.3f, 0.95f) : c;
            }
        }

        /// <summary>The lists from which the game draws its trees (three numbers for each), and the size of one tree.</summary>
        public static IEnumerable<(byte[], Vector3)> Woods()
        {
            if (!types.TryGetValue("TreeRenderer", out var t) || !typeof(UnityEngine.Object).IsAssignableFrom(t)) yield break;
            foreach (var r in UnityEngine.Object.FindObjectsOfType(t))
                if (Read(r, "PositionData") is TextAsset data && data != null) yield return (data.bytes, Read(r, "mesh") is Mesh m && m != null ? m.bounds.size : Vector3.zero);
        }

        /// <summary>A name for every weapon of a loadout, in the order in which the recording counts them.</summary>
        public static List<string> WeaponNames(string loadout)
        {
            var names = new List<string>(); var known = Read(encyclopedia, null, "WeaponLookup") as IDictionary;
            foreach (var line in loadout.Split('\n'))
            {
                var f = line.Split('\t'); if (f.Length != 3 || known == null || !known.Contains(f[2])) continue;
                var kind = known[f[2]]; var info = Read(kind, "info"); string name = info == null ? "" : Text(Read(info, "shortName")); if (name == "" && info != null) name = Text(Read(info, "weaponName"));
                if (Read(kind, "prefab") is GameObject prefab && prefab != null) foreach (var w in WeaponsIn(prefab)) names.Add(name);
            }
            return names;
        }

        // ---- the game's own instruments ----

        /// <summary>The head-up display that belongs to one aircraft, apart from the compass and the ladder that all share.</summary>
        public static GameObject HudOf(GameObject model)
        {
            var a = aircraft != null ? model.GetComponent(aircraft) : null; if (a == null) return null;
            return Read(Read(Read(a, "definition"), "aircraftParameters"), "HUDExtras") as GameObject is GameObject g && g != null ? g : null;
        }
        /// <summary>
        /// From when on the game warns the pilot of this aircraft, and with which sound: for the horn, the voices, and one for each engine. The limits
        /// sit in its head-up display. There are two of those, one that floats in the cockpit and a flat one, and the first one has the most of them.
        /// </summary>
        public static Callouts.Limits LimitsOf(GameObject model, Dictionary<string, AudioClip> sounds, List<AudioClip> engines)
        {
            var l = new Callouts.Limits(); var a = aircraft != null ? model.GetComponent(aircraft) : null; if (a == null) return l;
            var all = Read(Read(a, "definition"), "aircraftParameters"); if (Value(all, "takeoffSpeed") > 1f) l.Takeoff = Value(all, "takeoffSpeed");
            var solid = Read(all, "physicalHUDExtras") as GameObject; string name = Text(Read(all, "aircraftName"));
            if (solid == null && name != "") { solid = Resources.Load<GameObject>(name + "_PhysicalHUDExtras"); if (solid == null) solid = Resources.Load<GameObject>("PhysicalHUDExtras/" + name + "_PhysicalHUDExtras"); }
            void Take(object from, string field, string key) { if (!sounds.ContainsKey(key) && Clip(from, field) is AudioClip c) sounds[key] = c; }
            foreach (var hud in new[] { solid, Read(all, "HUDExtras") as GameObject })
            {
                if (hud == null) continue;
                foreach (string kind in new[] { "PhysicalAoADisplay", "AoADisplay" }) foreach (var c in Find(hud, kind)) { if (float.IsNaN(l.StallAngle)) { l.StallAngle = Value(c, "hornThreshold"); l.StallSpeed = Value(c, "velocityThreshold"); } Take(c, "stallHorn", "horn"); Take(c, "stallVoice", "stall"); }
                foreach (string kind in new[] { "PhysicalSpeedGauge", "SpeedGauge" }) foreach (var c in Find(hud, kind)) { if (float.IsNaN(l.Overspeed) && Value(c, "overspeedThreshold") > 1f) l.Overspeed = Value(c, "overspeedThreshold"); Take(c, "overspeedVoice", "overspeed"); }
                foreach (string kind in new[] { "PhysicalGearIndicator", "GearIndicator" }) foreach (var c in Find(hud, kind)) { if (float.IsNaN(l.GearSpeed) && Value(c, "speedLimit") > 1f) l.GearSpeed = Value(c, "speedLimit") / 3.6f; Take(c, "raiseGearVoice", "raise"); if (Read(c, "lowerGearWarning") is bool b && b) Take(c, "lowerGearVoice", "lower"); }
                foreach (var c in Find(hud, "PhysicalFuelGauge")) { if (float.IsNaN(l.Fuel)) l.Fuel = Value(c, "warnThreshold"); Take(c, "lowFuelClip", "fuel"); }
            }
            foreach (var g in Find(model, "LandingGear")) if (Value(g, "foldSpeed") > 0f) l.Fold = Mathf.Max(1f, Mathf.Abs(Value(g, "foldDegrees")) / Value(g, "foldSpeed") + 1f);
            var names = new Dictionary<Component, string>(); foreach (var (p, n) in PartsIn(model)) names[p] = n;
            foreach (string kind in new[] { "Turbojet", "Turbofan", "TurbineEngine", "DuctedFan", "PropFan", "RotorShaft" })
                foreach (var e in Find(model, kind))
                {
                    if (!(Clip(e, "failureMessageAudio") is AudioClip says)) continue; var own = new Callouts.Engine { Sums = kind == "Turbofan" };
                    void Part(object p, float weight, float least) { if (p is Component c && c != null && names.TryGetValue(c, out var n)) own.Needs.Add((n, weight, least)); }
                    float limit = kind == "Turbojet" ? Value(e, "damageThreshold") : Value(e, "criticalDamageThreshold");
                    foreach (var p in List(e, "criticalParts")) if (kind == "Turbofan") Part(Read(p, "part"), Value(p, "weight"), Value(p, "threshold")); else Part(p, 1f, limit);
                    if (own.Needs.Count == 0) Part(PartAbove(e), 1f, 0f); if (own.Needs.Count == 0) continue; l.Engines.Add(own); engines.Add(says);
                }
            return l;
        }
        /// <summary>What is on the screens in the cockpit of an aircraft.</summary>
        public static GameObject ScreenOf(GameObject model) { foreach (var c in Find(model, "Cockpit")) if (Read(c, "tacScreenUIPrefab") is GameObject g && g != null) return g; return null; }
        public static object FlightHud { get { var i = types.TryGetValue("FlightHud", out var t) ? Read(t, null, "i") : null; return IsGone(i) ? null : i; } }

        private static Type theme;
        /// <summary>One of the colors that the player can choose for the game's displays.</summary>
        public static Color Theme(string name, Color otherwise)
        {
            if (theme == null) types.TryGetValue("ThemeManager", out theme);
            return Read(Read(theme == null ? null : Read(theme, null, "Active"), "ColorTheme"), name) is Color c && c.r + c.g + c.b > 0.1f ? c : otherwise;
        }

        /// <summary>The game's target camera and the lettering over its picture.</summary>
        public static (GameObject Camera, GameObject Canvas) TargetCamera { get { var i = Read(assets, null, "i"); return (Read(i, "targetCam") as GameObject, Read(i, "targetScreenCanvas") as GameObject); } }

        /// <summary>How bright the day is, as the target camera measures it.</summary>
        public static float Daylight => Read(Read(level, null, "i"), "GetAmbientLight") is float f ? f : 0.4f;

        private static MethodInfo grid; private static ConstructorInfo spot;
        /// <summary>The square on the game's map in which a place is, or nothing.</summary>
        public static string GridOf(Vector3 at)
        {
            var labels = types.TryGetValue("DynamicMap", out var map) ? Read(Read(map, null, "i"), "gridLabels") : null; if (IsGone(labels)) return "";
            if (grid == null) { grid = labels.GetType().GetMethod("GetGridPosition", Any); spot = grid?.GetParameters()[0].ParameterType.GetConstructor(new[] { typeof(Vector3) }); }
            try { return grid == null || spot == null ? "" : grid.Invoke(labels, new[] { spot.Invoke(new object[] { at }) }) as string ?? ""; } catch (TargetInvocationException) { return ""; }
        }

        /// <summary>What an aircraft weighs, how hard it pushes and how hot it gets. Zero: not known.</summary>
        internal struct Machine { public float Empty, Fuel, Thrust, Power, Cool, Hot, Burner, BurnerFrom, BurnerTo; /// <summary>For each weapon, in the order in which the recording counts them.</summary>
            public List<float> Weapons; }

        public static Machine MachineOf(GameObject model, string loadout)
        {
            var m = new Machine { Weapons = new List<float>() }; if (model == null) return m;
            foreach (var p in Find(model, "UnitPart")) m.Empty += Mathf.Max(0f, Value(p, "mass"));
            foreach (var t in Find(model, "FuelTank")) m.Fuel += Mathf.Max(0f, Value(t, "fuelCapacity"));
            foreach (var e in Find(model, "Turbojet")) m.Thrust += Value(e, "maxThrust"); foreach (var e in Find(model, "Turbofan")) m.Thrust += Value(e, "staticThrust");
            foreach (var n in Find(model, "JetNozzle"))
            {
                if (m.Hot <= 0f) { m.Cool = Value(n, "IRMin"); m.Hot = Value(n, "IRMax"); foreach (var a in List(n, "afterburners")) { m.Burner += Value(a, "IRIntensity"); m.BurnerFrom = Value(a, "throttleStart"); m.BurnerTo = Value(a, "throttleEnd"); } }
                foreach (var a in List(n, "afterburners")) m.Thrust += Value(a, "thrust");
            }
            foreach (var e in Find(model, "TurbineEngine")) { m.Power += Value(e, "maxPower"); if (m.Hot <= 0f) { m.Cool = Value(e, "IRMin"); m.Hot = Value(e, "IRMax"); } }
            var known = Read(encyclopedia, null, "WeaponLookup") as IDictionary;
            foreach (var line in loadout.Split('\n'))
            {
                var f = line.Split('\t'); if (f.Length != 3 || known == null || !known.Contains(f[2])) continue;
                float all = Mathf.Max(0f, Value(known[f[2]], "mass")); var own = new List<GameObject>(); if (Read(known[f[2]], "prefab") is GameObject prefab && prefab != null) own.AddRange(WeaponsIn(prefab));
                if (own.Count == 0) m.Empty += all; else foreach (var w in own) m.Weapons.Add(all / own.Count);
            }
            return m;
        }

        /// <summary>Whether the player chose feet and knots. Nothing: the game does not say.</summary>
        public static bool? ImperialUnits { get { var v = types.TryGetValue("PlayerSettings", out var t) ? Read(t, null, "unitSystem") : null; return v == null ? (bool?)null : Convert.ToInt32(v) == 1; } }

        internal enum ArmKind { Other, Gun, Turret, Missile, Lased, Bomb }
        /// <summary>What the sight of a weapon needs to know.</summary>
        internal sealed class Weaponry
        {
            public ArmKind Kind; public float Max, Min, Align, Slowest, Muzzle, Burst; private readonly Component missile; private readonly MethodInfo reach; private readonly object[] asks = new object[6];
            public Weaponry(Component missile) { this.missile = missile; reach = missile == null ? null : missile.GetType().GetMethod("CalcRange", Any); if (reach != null && reach.GetParameters().Length != 6) reach = null; }
            /// <summary>How far it would fly if it were fired now, and from how far nobody could outrun it. The game works that out itself.</summary>
            public float Reach(float speed, float from, float to, float far, float targetSpeed, out float sure)
            {
                sure = Max; if (reach == null) return Max;
                try { asks[0] = speed; asks[1] = from; asks[2] = to; asks[3] = far; asks[4] = targetSpeed; asks[5] = 0f; float r = (float)reach.Invoke(missile, asks); sure = (float)asks[5]; return float.IsNaN(r) || r < 1f ? Max : r; }
                catch (TargetInvocationException) { return Max; }
            }
        }
        public static Weaponry ArmOf(string name)
        {
            if (Read(encyclopedia, null, "WeaponLookup") is IDictionary known)
                foreach (var kind in known.Values)
                {
                    var info = Read(kind, "info"); if (IsGone(info) || Text(Read(info, "shortName")) != name && Text(Read(info, "weaponName")) != name) continue; bool Is(string what) => Read(info, what) is bool b && b;
                    var need = Read(info, "targetRequirements"); var shot = Read(info, "weaponPrefab") as GameObject; var own = shot != null && missile != null ? shot.GetComponent(missile) : null; bool turns = Read(kind, "prefab") is GameObject g && g != null && Find(g, "Turret").GetEnumerator().MoveNext();
                    return new Weaponry(own) { Kind = turns ? ArmKind.Turret : Is("boresight") ? ArmKind.Gun : Is("bomb") ? ArmKind.Bomb : Is("cargo") || Is("troops") || Is("sling") ? ArmKind.Other : Is("laserGuided") ? ArmKind.Lased : Is("missile") ? ArmKind.Missile : ArmKind.Other,
                        Max = Value(need, "maxRange"), Min = Value(need, "minRange"), Align = Value(need, "minAlignment"), Slowest = Value(need, "minOwnerSpeed"), Muzzle = Value(info, "muzzleVelocity"), Burst = Value(info, "airburstHeight") };
                }
            return null;
        }
        /// <summary>The symbols that the game shows for a kind of weapon.</summary>
        public static GameObject SymbolsOf(ArmKind kind)
        {
            var hud = types.TryGetValue("CombatHUD", out var t) ? Read(t, null, "i") : null; if (IsGone(hud)) return null; string name = kind == ArmKind.Gun ? "BoresightUI" : kind == ArmKind.Turret ? "TurretUI" : kind == ArmKind.Bomb ? "BombingUI" : kind == ArmKind.Lased ? "LaserGuidedUI" : kind == ArmKind.Missile ? "MissileUI" : "";
            return name != "" && Read(hud, name) is GameObject g && g != null ? g : null;
        }

        private static readonly Dictionary<string, Func<float, string>> units = new Dictionary<string, Func<float, string>>();
        /// <summary>A number the way the game writes it, in the units that the player chose.</summary>
        public static string UnitText(string how, float v)
        {
            if (!units.TryGetValue(how, out var f))
            {
                var m = MethodOf("UnitConverter", how); f = m != null && m.IsStatic && m.ReturnType == typeof(string) && m.GetParameters().Length == 1 ? (Func<float, string>)Delegate.CreateDelegate(typeof(Func<float, string>), m, false) : null;
                units[how] = f ??= x => x.ToString("0");
            }
            return f(v);
        }
        public static string HourText(float hours, bool seconds) { int s = Mathf.Max(0, Mathf.FloorToInt(hours * 3600f + 0.01f)); return (s / 3600).ToString("00") + ":" + (s / 60 % 60).ToString("00") + (seconds ? ":" + (s % 60).ToString("00") : ""); }

        /// <summary>The game's picture of a weapon, by its short name.</summary>
        public static Sprite WeaponIcon(string name)
        {
            if (Read(encyclopedia, null, "WeaponLookup") is IDictionary known)
                foreach (var kind in known.Values) { var info = Read(kind, "info"); if (!IsGone(info) && (Text(Read(info, "shortName")) == name || Text(Read(info, "weaponName")) == name) && Read(info, "weaponIcon") is Sprite s && s != null) return s; }
            return null;
        }

        private static readonly Dictionary<string, bool> guns = new Dictionary<string, bool>();
        /// <summary>Whether the weapon with this short name fires rounds, not missiles or bombs.</summary>
        public static bool IsGun(string name)
        {
            if (guns.TryGetValue(name, out bool yes)) return yes;
            if (Read(encyclopedia, null, "WeaponLookup") is IDictionary known)
                foreach (var kind in known.Values)
                {
                    var info = Read(kind, "info"); if (IsGone(info) || Text(Read(info, "shortName")) != name && Text(Read(info, "weaponName")) != name) continue;
                    yes = Read(kind, "prefab") is GameObject g && g != null && Find(g, "Gun").GetEnumerator().MoveNext(); break;
                }
            return guns[name] = yes;
        }

        /// <summary>The short name of the weapon that a missile or bomb is, or nothing.</summary>
        public static string WeaponNameOf(GameObject model) { var m = missile != null && model != null ? model.GetComponent(missile) : null; var info = m == null ? null : Read(m, "info"); if (IsGone(info)) return ""; string s = Text(Read(info, "shortName")); return s != "" ? s : Text(Read(info, "weaponName")); }

        private static ConstructorInfo NewHost()
        {
            if (!types.TryGetValue("HostOptions", out var host) || !types.TryGetValue("SocketType", out var socket) || !types.TryGetValue("GameState", out var state) || !types.TryGetValue("MapKey", out var key)) return null;
            return host.GetConstructor(new[] { socket, state, key });
        }

        private static object MapFor(string path)
        {
            var key = Activator.CreateInstance(types["MapKey"]); Write(types["MapKey"], key, "Path", path);
            var args = new[] { key, null };
            return MethodOf("MapLoader", "TryResolveKey").Invoke(Read(loader, null, "i"), args) is bool ok && ok ? args[1] : null;
        }

        /// <summary>
        /// Starts single player on a map, the way the game's own mission menu does: with the recorded mission if it is still there,
        /// because that brings the same buildings, weather and time of day, and otherwise with an empty one.
        /// </summary>
        public static void StartMap(string map, string missionName)
        {
            // Recordings of a mission without a map of its own carry the name of the game's standard scene.
            // So do those that a guest made in someone else's match before Debrief 0.9.1, on whichever map that was: there the mission knows.
            var place = MapFor(map); bool vague = place == null && map == "GameWorld";
            if (place == null && !vague) throw new InvalidOperationException("The map '" + map + "' is not installed.");
            object chosen = null;
            MethodOf("MissionGroup", "Init").Invoke(null, null);
            foreach (var group in (IEnumerable)Read(types["MissionGroup"], null, "AllGroups"))
            {
                if (chosen != null || missionName == "") break;
                // One group that cannot be read (the Steam workshop, say) should not hide the others.
                try
                {
                    foreach (var key in (IEnumerable)Read(group, "GetMissions"))
                    {
                        if (Text(Read(key, "Name")) != missionName) continue;
                        var args = new[] { key, null, null };
                        if (!(MethodOf("MissionSaveLoad", "TryLoad").Invoke(null, args) is bool ok && ok) || args[1] == null) continue;
                        var own = MapFor(Text(Read(Read(args[1], "MapKey"), "Path")));
                        if (vague && own != null) place = own; else if (!ReferenceEquals(own, place)) continue;
                        chosen = args[1]; break;
                    }
                }
                catch (Exception e) { Plugin.Log.LogInfo("Skipped a group of missions: " + (e.InnerException ?? e).Message); }
            }
            place = place ?? MapFor(""); if (place == null) throw new InvalidOperationException("The map of this recording is not known.");
            var spot = Read(place, "JsonKey");
            if (chosen != null) MethodOf("MissionManager", "SetMission").Invoke(null, new[] { chosen, false });
            else MethodOf("MissionManager", "NewMission").Invoke(null, new[] { MethodOf("NewMissionConfig", "DefaultMission").Invoke(null, new[] { spot }) });
            Plugin.Log.LogInfo("Starting " + (chosen != null ? "the mission '" + missionName + "'" : "an empty mission") + " on " + Text(Read(spot, "Path")) + " for a replay.");
            var options = NewHost().Invoke(new[] { Enum.Parse(types["SocketType"], "Offline"), Enum.Parse(types["GameState"], "SinglePlayer"), spot });
            MethodOf("NetworkManagerNuclearOption", "StartHost").Invoke(Read(network, null, "i"), new[] { options });
        }

        /// <summary>Back to the main menu, as the game's own quit button does it.</summary>
        public static void LeaveMission() => MethodOf("NetworkManagerNuclearOption", "Stop").Invoke(Read(network, null, "i"), new object[] { true });

        // ---- units ----

        public static IEnumerable<Component> Units()
        {
            if (Read(registry, null, "allUnits") is IEnumerable list)
                foreach (var o in list)
                {
                    var c = (o is DictionaryEntry e ? e.Value : o) as Component;
                    if (c != null) yield return c;
                }
        }

        public static UnitKind KindOf(Component u)
        {
            var t = u.GetType();
            bool Is(Type k) => k != null && k.IsAssignableFrom(t);
            if (Is(aircraft)) return rotor != null && u.GetComponentInChildren(rotor, true) != null ? UnitKind.Helicopter : UnitKind.Aircraft;
            return Is(missile) ? UnitKind.Missile : Is(ship) ? UnitKind.Ship : Is(vehicle) ? UnitKind.Vehicle : Is(building) || Is(scenery) ? UnitKind.Building : UnitKind.Other;
        }

        /// <summary>What a unit made from this model would be.</summary>
        public static UnitKind KindOf(GameObject model) { var u = unit != null && model != null ? model.GetComponent(unit) : null; return u != null ? KindOf(u) : UnitKind.Other; }

        public static bool IsDisabled(Component u) => Read(u, "disabled") is bool b && b;
        /// <summary>Landed and put away, rather than destroyed. The game disables the aircraft in both cases.</summary>
        public static bool IsReturned(Component u) => Text(Read(u, "unitState")) == "Returned";

        /// <summary>
        /// Every object that belongs to a unit. Aircraft close to the player are simulated as separate parts that are no longer
        /// attached to the aircraft's own object, so looking only below that object misses them.
        /// </summary>
        public static IEnumerable<GameObject> Pieces(Component u)
        {
            yield return u.gameObject;
            if (Read(u, "partLookup") is IEnumerable parts)
                foreach (var p in parts) if (p is Component c && c != null && !c.transform.IsChildOf(u.transform)) yield return c.gameObject;
        }

        public static bool GearDown(Component u) => Read(u, "gearDeployed") is bool b && b;
        public static string NameOf(Component u) => Text(Read(u, "unitName"));
        private static uint IdOf(object id) => id == null ? 0 : Read(id, "Id") is uint n ? n : 0;
        public static uint GameId(Component u) => IdOf(Read(u, "persistentID"));
        public static uint OwnerId(Component u) => IdOf(Read(u, "ownerID"));
        public static uint TargetId(Component u) => IdOf(Read(u, "targetID"));

        /// <summary>Whom the pilot has selected first.</summary>
        public static uint AimOf(Component u)
        {
            foreach (var o in List(Read(u, "weaponManager"), "targetList")) if (o is Component c) return GameId(c);
            return 0;
        }

        /// <summary>Everybody the pilot has selected.</summary>
        public static IEnumerable<uint> AimsOf(Component u) { foreach (var o in List(Read(u, "weaponManager"), "targetList")) if (o is Component c) yield return GameId(c); }

        /// <summary>In the order in which they sit on a unit, which is the same for the unit and for its model.</summary>
        public static Component[] TurretsOf(GameObject from) => new List<Component>(Find(from, "Turret")).ToArray();

        /// <summary>The selected weapon and what is left of it, the fuel (0 to 1), and the flares. Below zero: not known.</summary>
        public static (string Weapon, int Rounds, float Fuel, int Flares) StatusOf(Component u)
        {
            string name = ""; int rounds = -1, flares = -1; float fuel = -1f; var station = Read(Read(u, "weaponManager"), "currentWeaponStation");
            if (station != null) { var info = Read(station, "WeaponInfo"); if (!IsGone(info)) { name = Text(Read(info, "shortName")); if (name == "") name = Text(Read(info, "weaponName")); } rounds = Mathf.RoundToInt(Value(station, "Ammo")); }
            if (Read(u, "GetFuelLevel") is float f && !float.IsNaN(f)) fuel = Mathf.Clamp01(f);
            foreach (var e in Find(u.gameObject, "FlareEjector")) { flares = Mathf.Max(0, flares) + Mathf.RoundToInt(Value(e, "ammo")); }
            return (name, rounds, fuel, flares);
        }

        public static string SideOf(Component u)
        {
            var hq = Read(u, "NetworkHQ"); var side = hq == null ? null : Read(hq, "faction");
            return side == null ? "" : Text(Read(side, "factionName"));
        }

        public static string PlayerOf(Component u) => PlayerName(Read(u, "Player"));
        public static string LocalPlayerName
        {
            get
            {
                types.TryGetValue("Player", out var t);
                if (t == null || !typeof(Component).IsAssignableFrom(t)) return "";
                foreach (var p in UnityEngine.Object.FindObjectsOfType(t)) if (Read(p, "IsLocalPlayer") is bool b && b) return PlayerName(p);
                return "";
            }
        }
        private static string PlayerName(object player)
        {
            var n = IsGone(player) ? null : Read(player, "GetPlayerName");
            return n == null ? "" : n is string s ? s : Text(Read(n, "SanitizedName") ?? Read(n, "RawSteamName"));
        }

        public static object DefinitionOf(Component u) { var d = Read(u, "definition"); return IsGone(d) ? null : d; }
        public static string ModelKey(object def)
        {
            if (def == null) return "";
            string k = Text(Read(def, "jsonKey"));
            return k != "" ? k : def is UnityEngine.Object o ? o.name : "";
        }
        public static string TypeName(object def) => def == null ? "" : Text(Read(def, "unitName"));
        public static string TypeCode(object def) => def == null ? "" : Text(Read(def, "code"));
        public static float SizeOf(object def, Component u)
        {
            float s = def == null ? 0 : Mathf.Max(Number(Read(def, "length")), Number(Read(def, "width")));
            return s > 0.5f ? s : Mathf.Max(3f, Number(Read(u, "maxRadius")) * 2f);
        }

        /// <summary>The original model for every unit type the game has loaded.</summary>
        public static Dictionary<string, GameObject> Models()
        {
            var found = new Dictionary<string, GameObject>();
            if (definition != null)
                foreach (var d in Resources.FindObjectsOfTypeAll(definition))
                {
                    string key = ModelKey(d);
                    if (key == "" || found.ContainsKey(key)) continue;
                    var model = ModelIn(d);
                    if (model != null) found[key] = model;
                }
            // Whatever is flying around right now also works as a model.
            foreach (var u in Units()) { string key = ModelKey(DefinitionOf(u)); if (key != "" && !found.ContainsKey(key)) found[key] = u.gameObject; }
            return found;
        }

        private static GameObject ModelIn(object def)
        {
            // Should the name ever change, take any object in the definition that carries a Unit.
            if (Read(def, "unitPrefab") is GameObject g && g != null) return g;
            for (var c = def.GetType(); c != null; c = c.BaseType)
                foreach (var f in c.GetFields(Any))
                    if (!f.IsStatic && typeof(GameObject).IsAssignableFrom(f.FieldType) && f.GetValue(def) is GameObject o && o != null && unit != null && o.GetComponent(unit) != null) return o;
            return null;
        }

        // ---- camera and cursor ----

        public static Behaviour CameraManager => Read(cameras, null, "i") as Behaviour;
        public static Camera MainCamera
        {
            get
            {
                var m = CameraManager;
                var c = m != null ? Read(m, "mainCamera") as Camera : null;
                return c != null ? c : Camera.main;
            }
        }
        public static Behaviour CockpitCamera { get { var m = CameraManager; return m != null ? Read(m, "cockpitCamRender") as Behaviour : null; } }

        /// <summary>What the game's camera does each frame besides moving: re-centre the world, set the exposure and carry the sun and moon along.</summary>
        public static void AfterCameraMoved()
        {
            var m = CameraManager;
            if (m == null) return;
            Read(cameras, m, "CheckOriginShift");
            Read(exposure, null, "UpdateExposure");
            var world = Read(level, null, "i");
            if (IsGone(world)) return;
            Carry(Read(cameras, m, "sunObject") as Component, Read(world, "sun") as Component, m.transform.position);
            Carry(Read(cameras, m, "moonObject") as Component, Read(world, "moon") as Component, m.transform.position);
        }
        private static void Carry(Component disc, Component light, Vector3 eye) { if (disc != null && light != null) disc.transform.position = eye - light.transform.forward * 40000f; }

        public static object CameraMode { get => Read(cameras, null, "cameraMode"); set { if (value != null) Write(cameras, null, "cameraMode", value); } }
        public static object OutsideCameraMode { get { var now = CameraMode; try { return now == null ? null : Enum.Parse(now.GetType(), "tv"); } catch (ArgumentException) { return null; } } }

        private static Behaviour menus;
        private static readonly List<object> silenced = new List<object>();
        /// <summary>Switches the game's own controls, so replay keys and clicks do not also fly the aircraft or fire.</summary>
        public static void SetGameInput(bool on)
        {
            if (on)
            {
                if (menus != null) menus.enabled = true;
                menus = null;
                foreach (var c in silenced) Write(c.GetType(), c, "enabled", true);
                silenced.Clear();
                return;
            }
            // Otherwise a click on our window would also press the game's button behind it.
            if (menus == null && Read(game, null, "eventSystem") is Behaviour e && e != null && e.enabled) { menus = e; e.enabled = false; }
            var all = Read(rewired, null, "controllers");
            if (all == null) return;
            var list = new List<object> { Read(all, "Keyboard"), Read(all, "Mouse") };
            list.AddRange(List(all, "Joysticks"));
            // Only what was on, so that a controller the player switched off stays off.
            foreach (var c in list) if (c != null && Read(c, "enabled") is bool b && b) { Write(c.GetType(), c, "enabled", false); silenced.Add(c); }
        }

        /// <summary>The hangars of the map. Those on ships belong to the match behind the replay, whose ships are hidden.</summary>
        public static IEnumerable<Component> HangarsOnMap()
        {
            if (types.TryGetValue("Hangar", out var t)) foreach (var o in UnityEngine.Object.FindObjectsOfType(t)) if (o is Component c && (ship == null || c.GetComponentInParent(ship) == null)) yield return c;
        }

        /// <summary>What a laser weapon does right now: how strong it is (0 when it is off), whom it is aimed at, and where its beam ends, seen from there or in the world.</summary>
        public static (float Power, uint Target, Vector3 End, bool Hits) BeamOf(Component laser)
        {
            if (!(Read(laser, "beamRenderer") is Renderer r) || r == null || !r.enabled) return (0f, 0, default, false);
            var target = Read(laser, "currentTarget") as Component; bool aimed = target != null && Read(laser, "currentTargetTransform") is Transform own && own != null; var end = Vector(laser, "hitOffset");
            return (Mathf.Clamp(Value(laser, "powerRatio"), 0.02f, 1f), aimed ? GameId(target) : 0, end, Read(laser, "hitTransform") is Transform h && h != null);
        }

        /// <summary>Everything still standing in the scene, wrecks included.</summary>
        public static IEnumerable<Component> UnitsInScene()
        {
            if (unit != null) foreach (var o in UnityEngine.Object.FindObjectsOfType(unit)) if (o is Component c) yield return c;
        }

        /// <summary>Where buildings stand on the map now, by type.</summary>
        public static Dictionary<string, List<Vector3>> Standing()
        {
            var found = new Dictionary<string, List<Vector3>>(); var origin = Origin;
            foreach (var u in UnitsInScene())
            {
                if (KindOf(u) != UnitKind.Building || IsDisabled(u)) continue;
                string key = ModelKey(DefinitionOf(u));
                if (!found.TryGetValue(key, out var list)) found[key] = list = new List<Vector3>();
                list.Add(u.transform.position - origin);
            }
            return found;
        }

        // ---- moving parts and paint, for the look-alikes in Puppets.cs ----

        public static IEnumerable<Component> Find(GameObject model, string script) => types.TryGetValue(script, out var t) && typeof(Component).IsAssignableFrom(t) ? model.GetComponentsInChildren(t, true) : new Component[0];

        public static IEnumerable<object> List(object from, string name) { if (from != null && Read(from, name) is IEnumerable all) foreach (var o in all) if (!IsGone(o)) yield return o; }
        public static float Value(object from, string name) => Number(Read(from, name));
        public static Vector3 Vector(object from, string name) => Read(from, name) is Vector3 v ? v : Vector3.zero;
        public static Transform Place(object from, string name) { var o = Read(from, name); return o is GameObject g && g != null ? g.transform : o is Component c && c != null ? c.transform : null; }

        public static HashSet<Renderer> RenderersNamed(GameObject model, string list)
        {
            var found = new HashSet<Renderer>();
            var u = unit != null ? model.GetComponent(unit) : null;
            if (u != null && Member(u.GetType(), list) != null) foreach (var r in List(u, list)) if (r is Renderer x) found.Add(x);
            return found;
        }

        /// <summary>The paint a living aircraft of this type and side wears, by the matching renderer on the original model.</summary>
        public static Dictionary<Renderer, Material> Paint(GameObject model, string key, string side)
        {
            var paint = new Dictionary<Renderer, Material>();
            if (part == null || aircraft == null) return paint;
            Component wearer = null;
            foreach (var u in Units())
                if (aircraft.IsAssignableFrom(u.GetType()) && !IsDisabled(u) && ModelKey(DefinitionOf(u)) == key && (wearer == null || SideOf(u) == side)) wearer = u;
            if (wearer == null) return paint;
            var worn = new Dictionary<string, List<Renderer>>();
            foreach (var p in List(wearer, "partLookup")) if (p is Component c) worn[c.name] = Painted(c);
            foreach (var p in model.GetComponentsInChildren(part, true))
            {
                if (!worn.TryGetValue(p.name, out var theirs)) continue;
                var ours = Painted(p);
                for (int i = 0; i < ours.Count && i < theirs.Count; i++) if (ours[i] != null && theirs[i] != null) paint[ours[i]] = theirs[i].sharedMaterial;
            }
            return paint;
        }

        private static readonly Dictionary<(Material, Color, Texture), Material> coated = new Dictionary<(Material, Color, Texture), Material>();
        /// <summary>
        /// Pods and racks come in a plain green and get the main color of the aircraft they hang under, in the moment the game hangs them there. A look-alike does
        /// not go through that, so its pods are painted here.
        /// </summary>
        /// <returns>How many pieces were painted.</returns>
        public static int PaintMounts(GameObject model, string key, string side)
        {
            var plain = new List<Renderer>(); var clad = new List<Renderer>(); foreach (var m in Find(model, "ColorableMount")) { foreach (var o in List(m, "colorableRenderers")) if (o is Renderer r) plain.Add(r); foreach (var o in List(m, "skinnableRenderers")) if (o is Renderer r) clad.Add(r); }
            if (plain.Count + clad.Count == 0) return 0; Texture skin = null; Color? color = null; float gloss = 0f; object worn = null; if (coated.Count > 400) coated.Clear();
            foreach (var p in model.GetComponentsInChildren(part, true)) { foreach (var r in Painted(p)) { var m = r != null ? r.sharedMaterial : null; if (m == null || !m.HasProperty("_Livery") || m.GetTexture("_Livery") == null) continue; skin = m.GetTexture("_Livery"); if (m.HasProperty("_Glossiness")) gloss = m.GetFloat("_Glossiness"); break; } if (skin != null) break; }
            foreach (var u in Units()) if (aircraft.IsAssignableFrom(u.GetType()) && !IsDisabled(u) && ModelKey(DefinitionOf(u)) == key) { var has = Read(Read(u, "weaponManager"), "liveryData"); if (IsGone(has)) continue; if (skin != null && Read(has, "Texture") as Texture == skin) { worn = has; break; } if (worn == null || SideOf(u) == side) worn = has; }
            if (worn != null && (skin == null || Read(worn, "Texture") as Texture == skin)) { if (skin == null) skin = Read(worn, "Texture") as Texture; foreach (var c in List(worn, "Colors")) { if (Read(c, "Color") is Color32 first) color = first; break; } }
            if (color == null && skin != null) color = Middle(skin); var paint = color ?? new Color(0.36f, 0.38f, 0.40f);
            void Coat(Renderer r, bool whole)
            {
                var all = r.sharedMaterials; for (int i = 0; i < 1 && i < all.Length; i++)
                {
                    var m = all[i]; if (m == null || whole && !m.HasProperty("_Color") || !whole && !m.HasProperty("_Livery")) continue; var k = (m, whole ? paint : Color.clear, whole ? null : skin); if (!coated.TryGetValue(k, out var made) || made == null) { made = coated[k] = new Material(m); if (whole) made.SetColor("_Color", paint); else if (skin != null) { made.SetTexture("_Livery", skin); if (made.HasProperty("_Glossiness")) made.SetFloat("_Glossiness", gloss); } }
                    all[i] = made;
                }
                r.sharedMaterials = all;
            }
            foreach (var r in plain) Coat(r, true); foreach (var r in clad) Coat(r, false); return plain.Count + clad.Count;
        }

        /// <summary>The color of a whole picture taken together.</summary>
        private static Color? Middle(Texture picture)
        {
            RenderTexture small = null; Texture2D copy = null; var was = RenderTexture.active;
            try
            {
                small = RenderTexture.GetTemporary(16, 16, 0, RenderTextureFormat.ARGB32); Graphics.Blit(picture, small); RenderTexture.active = small; copy = new Texture2D(16, 16, TextureFormat.RGBA32, false); copy.ReadPixels(new Rect(0, 0, 16, 16), 0, 0, false);
                var all = copy.GetPixels32(); float r = 0, g = 0, b = 0; foreach (var c in all) { r += c.r; g += c.g; b += c.b; } float n = all.Length * 255f; return new Color(r / n, g / n, b / n);
            }
            catch (Exception e) { Plugin.Log.LogWarning("The color of a livery could not be read: " + e.Message); return null; }
            finally { RenderTexture.active = was; if (small != null) RenderTexture.ReleaseTemporary(small); if (copy != null) UnityEngine.Object.Destroy(copy); }
        }

        private static List<Renderer> Painted(Component p)
        {
            var list = new List<Renderer>();
            var d = Read(p, "damageMaterial");
            if (d != null && Read(d, "renderers") is IEnumerable all) foreach (var o in all) list.Add(o as Renderer);
            if (list.Count == 0) { var own = p.GetComponent<Renderer>(); if (own != null) list.Add(own); }
            return list;
        }

        // ---- damage ----

        public static Component UnitOfPart(Component p) => Read(p, "parentUnit") as Component;
        public static float HealthOf(Component p) => Value(p, "hitPoints");
        public static Component PartAbove(Component c) => part != null ? c.GetComponentInParent(part) : null;
        public static Component UnitAbove(Component c) => unit != null ? c.GetComponentInParent(unit) : null;

        /// <summary>The parts of a living unit under names that also fit its original model.</summary>
        public static IEnumerable<(Component, string)> PartsOf(Component u) => Named(List(u, "partLookup"));
        public static IEnumerable<(Component, string)> PartsIn(GameObject model) => Named(part != null ? model.GetComponentsInChildren(part, true) : new object[0]);
        private static IEnumerable<(Component, string)> Named(IEnumerable<object> all)
        {
            var seen = new Dictionary<string, int>();
            foreach (var o in all)
                if (o is Component c && c != null) { string name = c.name.Replace("(Clone)", "").Trim(); seen.TryGetValue(name, out int n); seen[name] = n + 1; yield return (c, name + "#" + n); }   // a copy counts as the same thing
        }

        /// <summary>The renderers that show damage on a part, and those that vanish when it bursts.</summary>
        public static List<Renderer> DamageShownBy(Component p) { var list = Painted(p); list.RemoveAll(r => r == null); return list; }
        public static List<Renderer> LostWith(Component p) { var list = new List<Renderer>(); foreach (var o in List(p, "disintegrateObjects")) if (o is GameObject g && g.GetComponent<Renderer>() is Renderer r && r != null) list.Add(r); return list; }

        /// <summary>One-time effects of a part that bursts. Its fires report themselves.</summary>
        public static IEnumerable<string> BurstsOf(Component p) { foreach (var o in List(p, "disintegrationEffects")) if (o is GameObject g && !IsFire(g)) yield return g.name; }
        public static bool IsFire(GameObject effect) => fire != null && effect.GetComponent(fire) != null;

        /// <summary>The effects that fires and bursts were made from, by name.</summary>
        public static Dictionary<string, GameObject> DamageEffects()
        {
            var found = new Dictionary<string, GameObject>();
            void Add(GameObject g) { if (g != null && !g.scene.IsValid() && !found.ContainsKey(g.name)) found[g.name] = g; }
            // Whole effects first, then those that are part of a bigger one.
            for (int inner = 0; inner < 2 && fire != null; inner++)
                foreach (var o in Resources.FindObjectsOfTypeAll(fire)) if (o is Component c && (c.transform.parent != null) == (inner == 1)) Add(c.gameObject);
            if (part != null) foreach (var o in Resources.FindObjectsOfTypeAll(part)) foreach (var e in List(o, "disintegrationEffects")) Add(e as GameObject);
            return found;
        }

        /// <summary>The burnt-out hulk that a destroyed vehicle of this type leaves behind.</summary>
        public static GameObject WreckOf(GameObject model) { var v = model != null && vehicle != null ? model.GetComponent(vehicle) : null; return v != null && Read(v, "wreckage") is GameObject g && g != null ? g : null; }
        public static bool IsPilot(GameObject model) => model != null && pilot != null && model.GetComponent(pilot) != null;
        /// <summary>The flares an aircraft of this type throws out.</summary>
        public static GameObject FlareOf(GameObject model) { if (model != null) foreach (var e in Find(model, "FlareEjector")) if (Read(e, "flarePrefab") is GameObject g && g != null) return g; return null; }

        // ---- map ----

        public struct Icon { public Sprite Picture; public bool Turns; public float Size, Width, Length; }
        public static Dictionary<string, Icon> Icons()
        {
            var found = new Dictionary<string, Icon>();
            if (definition != null)
                foreach (var d in Resources.FindObjectsOfTypeAll(definition))
                {
                    string key = ModelKey(d);
                    if (key != "" && !found.ContainsKey(key) && Read(d, "mapIcon") is Sprite s && s != null)
                        found[key] = new Icon { Picture = s, Turns = Read(d, "mapOrient") is bool b && b, Size = Value(d, "mapIconSize"), Width = Value(d, "width"), Length = Value(d, "length") };
                }
            return found;
        }

        /// <summary>The picture of the whole map that the game's own map screen uses. Its middle is the map's zero point.</summary>
        public static Sprite MapPicture(out Vector2 size)
        {
            size = Vector2.zero;
            var m = Read(Read(level, null, "i"), "LoadedMapSettings");
            if (IsGone(m) || !(Read(m, "MapImage") is Sprite s) || s == null || !(Read(m, "MapSize") is Vector2 v) || v.x < 1f || v.y < 1f) return null;
            size = v; return s;
        }

        /// <summary>What the landscape counts as for the physics.</summary>
        public static int GroundLayers => types.TryGetValue("PhysicsLayers", out var t) && Read(t, null, "StaticsMask") is LayerMask m && m.value != 0 ? m.value : 1 << 6;

        /// <summary>The map's roads, each as a row of points (east, north).</summary>
        public static List<Vector2[]> Roads()
        {
            var found = new List<Vector2[]>();
            foreach (var road in List(Read(Read(Read(Read(level, null, "i"), "LoadedMapSettings"), "RoadNetwork"), "RoadNetwork"), "roads"))
            {
                var line = new List<Vector2>();
                foreach (var p in List(road, "points")) line.Add(new Vector2(Value(p, "x"), Value(p, "z")));
                if (line.Count > 1) found.Add(line.ToArray());
            }
            return found;
        }

        // ---- sound ----

        public static UnityEngine.Audio.AudioMixerGroup Mixer(bool heavy) => Read(Read(sound, null, "i"), heavy ? "HeavyEffectsMixer" : "EffectsMixer") as UnityEngine.Audio.AudioMixerGroup;
        /// <summary>One of the game's other channels, each of which has a volume of its own in the game's menu.</summary>
        public static UnityEngine.Audio.AudioMixerGroup MixerNamed(string name) => Read(Read(sound, null, "i"), name) as UnityEngine.Audio.AudioMixerGroup;
        /// <summary>How muffled outside sound is and how much of it gets through: the game changes both in the cockpit and under high G.</summary>
        public static float[] Hearing { get { var m = Mixer(false); return m != null && m.audioMixer.GetFloat("EffectLowPassCutoff", out float cut) && m.audioMixer.GetFloat("EffectChorusDryMix", out float dry) ? new[] { cut, dry } : null; } }
        public static void SetHearing(float cutoff, float dry) { try { MethodOf("AudioMixerVolume", "SetEffectsAudioFilterStrength")?.Invoke(null, new object[] { cutoff, dry }); } catch (TargetInvocationException) { } }
        private static readonly Dictionary<GameObject, float> yields = new Dictionary<GameObject, float>();
        /// <summary>The strength of an explosion, as its sound sees it.</summary>
        public static float LoudestYield(GameObject effect)
        {
            if (yields.TryGetValue(effect, out float most)) return most;
            foreach (var a in Find(effect, "ExplosionAudio")) foreach (var s in List(a, "explosionSounds")) most = Mathf.Max(most, Value(s, "yield"));
            return yields[effect] = most;
        }
        public static AudioClip SonicBoom => Clip(Read(assets, null, "i"), "sonicBoom");
        public static AudioSource Speaker(object from, string name) => Read(from, name) is AudioSource s && s != null ? s : null;
        public static AudioClip Clip(object from, string name) => Read(from, name) is AudioClip s && s != null ? s : null;

        /// <summary>The guns an aircraft or vehicle has, on itself or on what was hung under it.</summary>
        public static IEnumerable<Component> GunsOf(GameObject model, string loadout)
        {
            foreach (var g in Find(model, "Gun")) yield return g;
            if (loadout == "" || !(Read(encyclopedia, null, "WeaponLookup") is IDictionary known)) yield break;
            foreach (var line in loadout.Split('\n'))
            {
                var f = line.Split('\t');
                if (f.Length == 3 && known.Contains(f[2]) && Read(known[f[2]], "prefab") is GameObject prefab && prefab != null) foreach (var g in Find(prefab, "Gun")) yield return g;
            }
        }

        /// <summary>The laser weapons, in the same way.</summary>
        public static IEnumerable<Component> LasersOf(GameObject model, string loadout)
        {
            foreach (var g in Find(model, "Laser")) yield return g;
            if (loadout == "" || !(Read(encyclopedia, null, "WeaponLookup") is IDictionary known)) yield break;
            foreach (var line in loadout.Split('\n'))
            {
                var f = line.Split('\t');
                if (f.Length == 3 && known.Contains(f[2]) && Read(known[f[2]], "prefab") is GameObject prefab && prefab != null) foreach (var g in Find(prefab, "Laser")) yield return g;
            }
        }

        // ---- controls, weapons and gun rounds ----

        /// <summary>Where Unity tells the shaders what time it is, or null.</summary>
        public static MethodInfo ShaderClock
        {
            get
            {
                try
                {
                    var t = Type.GetType("UnityEngine.Rendering.Universal.ScriptableRenderer, Unity.RenderPipelines.Universal.Runtime");
                    var m = t == null ? null : Array.Find(t.GetMethods(Any | BindingFlags.DeclaredOnly), x => x.Name == "SetShaderTimeValues");
                    var ps = m?.GetParameters();
                    return ps != null && ps.Length >= 2 && ps[1].ParameterType == typeof(float) ? m : null;
                }
                catch { return null; }
            }
        }

        public static MethodInfo MethodOf(string type, string method, string nested = null)
        {
            if (!types.TryGetValue(type, out var t)) return null;
            if (nested != null) t = t.GetNestedType(nested, Any);
            return t?.GetMethod(method, Any);
        }

        public static object InputsOf(Component u) => Read(u, "GetInputs");

        // Set number, hardpoint number, hardpoint.
        private static IEnumerable<(int, int, object)> Hardpoints(Component u)
        {
            var manager = Read(u, "weaponManager");
            if (IsGone(manager)) yield break;
            int i = 0;
            foreach (var set in List(manager, "hardpointSets"))
            {
                int k = 0;
                foreach (var h in List(set, "hardpoints")) yield return (i, k++, h);
                i++;
            }
        }

        /// <summary>Everything that hangs under an aircraft, with a name for the place and the pattern it was made from.</summary>
        public static IEnumerable<(string Place, Transform Hung, Transform Pattern)> HangingOf(Component u)
        {
            foreach (var (set, spot, h) in Hardpoints(u))
                if (Read(h, "spawnedPrefab") is GameObject hanging && hanging != null) yield return (set + "." + spot, hanging.transform, Read(Read(Read(h, "mount"), "WeaponMount"), "prefab") is GameObject g && g != null ? g.transform : null);
        }
        /// <summary>Whether a script is one of the game or of Unity. All others come from mods.</summary>
        public static bool FromGame(Type t) { var a = t.Assembly; if (unit != null && a == unit.Assembly) return true; string n = a.GetName().Name; return n.StartsWith("Unity", StringComparison.Ordinal) || n.StartsWith("Mirage", StringComparison.Ordinal) || n == "mscorlib" || n == "netstandard"; }

        /// <summary>What hangs under an aircraft, and the weapons themselves in a fixed order.</summary>
        public static string LoadoutOf(Component u, List<GameObject> weapons)
        {
            var text = new System.Text.StringBuilder();
            weapons.Clear();
            foreach (var (set, spot, h) in Hardpoints(u))
            {
                if (!(Read(h, "spawnedPrefab") is GameObject hanging) || hanging == null) continue;
                var kind = Read(Read(h, "mount"), "WeaponMount");
                string key = IsGone(kind) ? "" : Text(Read(kind, "jsonKey"));
                if (key == "") continue;
                text.Append(set).Append('\t').Append(spot).Append('\t').Append(key).Append('\n');
                foreach (var w in WeaponsIn(hanging)) weapons.Add(w);
            }
            return text.ToString();
        }

        /// <summary>
        /// The laser weapons of a unit: those that are built in, and then those that hang under it. In flight the game takes an aircraft apart into
        /// loose pieces, so what hangs under a wing is no longer below the aircraft's own object.
        /// </summary>
        public static List<Component> LasersOf(Component u)
        {
            var found = new List<Component>(Find(u.gameObject, "Laser"));
            foreach (var (_, _, h) in Hardpoints(u)) if (Read(h, "spawnedPrefab") is GameObject hanging && hanging != null) foreach (var l in Find(hanging, "Laser")) if (!found.Contains(l)) found.Add(l);
            return found;
        }

        /// <summary>
        /// The bay doors and cargo ramps that open for weapons, with how long they stay open and below which part the weapons hang. First those of the
        /// aircraft, then those of the launchers. A door that serves several places comes up once for each.
        /// </summary>
        public static IEnumerable<(Behaviour Door, float Stays, Transform Under)> DoorsOf(Component u, List<GameObject> weapons)
        {
            foreach (var (_, _, h) in Hardpoints(u)) foreach (var d in List(h, "bayDoors")) if (d is Behaviour door && door != null) yield return (door, Value(h, "doorOpenDuration"), Place(h, "transform"));
            if (mountedMissile == null) yield break;
            foreach (var w in weapons)
                if (w != null && w.GetComponent(mountedMissile) is Component m && m != null) foreach (var d in List(m, "bayDoors")) if (d is Behaviour door && door != null) yield return (door, Value(m, "doorOpenDuration"), w.transform);
        }
        public static Component UnitOf(GameObject model) => unit != null ? model.GetComponent(unit) : null;

        /// <summary>Width, height and length of a type of unit.</summary>
        public static Vector3? MeasuresOf(GameObject model) { var u = model != null ? UnitOf(model) : null; var d = u != null ? DefinitionOf(u) : null; return d == null ? (Vector3?)null : new Vector3(Value(d, "width"), Value(d, "height"), Value(d, "length")); }
        /// <summary>How high the middle of a unit is above what it stands on.</summary>
        public static float LiftOf(GameObject model) { var u = model != null ? UnitOf(model) : null; var d = u != null ? DefinitionOf(u) : null; return d == null ? 0f : Vector(d, "spawnOffset").y; }
        /// <summary>The frame and the parachutes with which the game drops a vehicle or a container.</summary>
        public static GameObject AirdropOf(GameObject model) { foreach (var n in new[] { "GroundVehicle", "Container" }) foreach (var c in Find(model, n)) if (Read(c, "parachuteSystem") is GameObject g && g != null) return g; return null; }
        /// <summary>The middle of the floor of the cargo hold, as the aircraft sees it.</summary>
        /// <param name="size">How wide, high and long it is.</param>
        public static Vector3? HoldOf(GameObject model, out Vector3 size)
        {
            size = Vector3.zero; var u = UnitOf(model); if (u == null) return null; float best = 1f; Vector3? found = null;
            foreach (var set in List(Read(u, "weaponManager"), "hardpointSets")) { var room = Vector(set, "dimensions"); if (room.x * room.y * room.z <= best) continue; foreach (var h in List(set, "hardpoints")) if (Place(h, "transform") is Transform t) { best = room.x * room.y * room.z; size = room; found = model.transform.InverseTransformPoint(t.position); break; } }
            return found;
        }

        /// <summary>How long it takes from the trigger until a weapon has left its rail.</summary>
        public static float LeadOf(GameObject weapon)
        {
            if (mountedMissile == null || !(weapon.GetComponent(mountedMissile) is Component m) || m == null) return 0f;
            float speed = Value(m, "railSpeed"); return Mathf.Clamp(Value(m, "railDelay") + (speed > 0.01f ? Value(m, "railLength") / speed : 0f), 0f, 5f);
        }

        /// <summary>True while something holds the door open. It closes by itself after that.</summary>
        public static bool HeldOpen(Behaviour door) => door.enabled && (door.GetType().Name == "CargoRamp" ? !(Read(door, "rampState") is Enum state) || state.ToString() != "closing" : Value(door, "openTimer") > 0f);

        private static IEnumerable<GameObject> WeaponsIn(GameObject hanging)
        { if (weapon != null) foreach (var w in hanging.GetComponentsInChildren(weapon, true)) yield return w.gameObject; }

        /// <summary>The patterns of the weapons that Arm would hang under it, in the same order.</summary>
        public static List<GameObject> ArmsOf(GameObject model, string loadout)
        {
            var weapons = new List<GameObject>(); var u = unit != null ? model.GetComponent(unit) : null; if (u == null || hardpoint == null) return weapons; var wanted = new Dictionary<(int, int), string>();
            foreach (var line in loadout.Split('\n')) { var f = line.Split('\t'); if (f.Length == 3 && int.TryParse(f[0], out int a) && int.TryParse(f[1], out int b)) wanted[(a, b)] = f[2]; }
            var known = Read(encyclopedia, null, "WeaponLookup") as IDictionary; foreach (var (set, spot, h) in Hardpoints(u)) if (wanted.TryGetValue((set, spot), out var key) && known != null && known.Contains(key) && Read(known[key], "prefab") is GameObject prefab && prefab != null) weapons.AddRange(WeaponsIn(prefab)); return weapons;
        }

        /// <summary>Where each of these weapons hangs and how it leaves, in the same order. A weapon that never becomes a missile has no name for its shot.</summary>
        public static List<Slot> SlotsOf(GameObject model, string loadout)
        {
            var all = new List<Slot>(); var u = unit != null ? model.GetComponent(unit) : null; if (u == null || hardpoint == null) return all; var wanted = new Dictionary<(int, int), string>(); var home = model.transform;
            foreach (var line in loadout.Split('\n')) { var f = line.Split('\t'); if (f.Length == 3 && int.TryParse(f[0], out int a) && int.TryParse(f[1], out int b)) wanted[(a, b)] = f[2]; }
            var known = Read(encyclopedia, null, "WeaponLookup") as IDictionary;
            foreach (var (set, spot, h) in Hardpoints(u))
            {
                if (!wanted.TryGetValue((set, spot), out var key) || known == null || !known.Contains(key) || !(Read(known[key], "prefab") is GameObject prefab) || prefab == null) continue; var at = Place(h, "transform"); var root = prefab.transform;
                var hung = (at != null ? home.worldToLocalMatrix * at.localToWorldMatrix : Matrix4x4.identity) * Matrix4x4.TRS(root.localPosition, root.localRotation, root.localScale) * root.worldToLocalMatrix;
                foreach (var w in WeaponsIn(prefab))
                {
                    var s = new Slot(); if (at != null && mountedMissile != null && w.GetComponent(mountedMissile) is Component m && m != null)
                    {
                        var full = hung * w.transform.localToWorldMatrix; s.At = U.V(full.MultiplyPoint3x4(Vector3.zero)); s.Way = U.V(full.MultiplyVector(Rail(m)).normalized); s.Length = Mathf.Max(0f, Value(m, "railLength")); s.Speed = Value(m, "railSpeed"); s.Delay = Value(m, "railDelay");
                        s.Shot = Read(Read(m, "info"), "weaponPrefab") is GameObject shot && shot != null && UnitOf(shot) is Component flies && flies != null ? ModelKey(DefinitionOf(flies)) : "";
                    }
                    all.Add(s);
                }
            }
            return all;
        }
        /// <summary>The way on which a weapon leaves its rail, as the weapon sees it.</summary>
        public static Vector3 Rail(Component m) { switch (Text(Read(m, "railDirection"))) { case "Down": return Vector3.down; case "Up": return Vector3.up; case "Left": return Vector3.left; case "Right": return Vector3.right; case "Backward": return Vector3.back; default: return Vector3.forward; } }
        /// <summary>The part of a launcher that turns the next weapon to the door, or nothing.</summary>
        public static Component MissileOn(GameObject weapon) => mountedMissile != null && weapon != null ? weapon.GetComponent(mountedMissile) : null;

        /// <summary>Hangs recorded weapons under a copy of an aircraft. Returns them in the same order as LoadoutOf.</summary>
        /// <param name="hung">Gets everything that was hung on, by the name of its place.</param>
        public static List<GameObject> Arm(GameObject model, string loadout, Dictionary<string, Transform> hung = null)
        {
            var weapons = new List<GameObject>();
            var u = unit != null ? model.GetComponent(unit) : null;
            if (u == null || hardpoint == null) return weapons;
            var wanted = new Dictionary<(int, int), string>();
            foreach (var line in loadout.Split('\n')) { var f = line.Split('\t'); if (f.Length == 3 && int.TryParse(f[0], out int a) && int.TryParse(f[1], out int b)) wanted[(a, b)] = f[2]; }
            var known = Read(encyclopedia, null, "WeaponLookup") as IDictionary;
            var show = hardpoint.GetMethod("ShowPylon", Any);
            foreach (var (set, spot, h) in Hardpoints(u))
            {
                object kind = wanted.TryGetValue((set, spot), out var key) && known != null && known.Contains(key) ? known[key] : null;
                try
                {
                    if (IsGone(kind)) { show?.Invoke(h, new object[] { false }); continue; }
                    if (Read(kind, "prefab") is GameObject prefab && prefab != null && Place(h, "transform") is Transform at)
                        { var made = UnityEngine.Object.Instantiate(prefab, at); if (hung != null) hung[set + "." + spot] = made.transform; weapons.AddRange(WeaponsIn(made)); }
                    // Which pylon goes with a weapon is the game's own decision, so let it make that for the copy.
                    if (!(Read(kind, "Cargo") is bool c && c) && Member(hardpoint, "mount") is FieldInfo m) m.SetValue(h, Activator.CreateInstance(m.FieldType, kind));
                    show?.Invoke(h, new object[] { true });
                }
                catch (Exception e) { Plugin.Log.LogWarning("Weapon " + key + " will be missing from " + model.name + ": " + (e.InnerException ?? e).Message); }
            }
            return weapons;
        }

        /// <summary>The round a gun just added, or null when it is one you cannot see.</summary>
        public static object NewestRound(object gunfire)
        {
            if (!(Read(gunfire, "bullets") is IList all) || all.Count == 0) return null;
            var b = all[all.Count - 1];
            return IsGone(Read(b, "tracer")) ? null : b;
        }
        public static Component RoundOwner(object gunfire) { var o = Read(gunfire, "owner") as Component; return o != null ? o : null; }
        public static Vector3 RoundPosition(object round) { var p = Read(round, "position"); return new Vector3(Value(p, "x"), Value(p, "y"), Value(p, "z")); }
        public static GameObject TracerModel => Read(Read(assets, null, "i"), "tracer") is GameObject g && g != null ? g : null;

        public static GameObject Splash => Read(Read(assets, null, "i"), "splash_large") is GameObject g && g != null ? g : null;
        public static GameObject SmallSplash => Read(Read(assets, null, "i"), "rotorStrike_water") is GameObject g && g != null ? g : null;

        // Besides the sea, which is at height 0, the game has lakes and pools.
        private static Func<Vector3, Vector3> onWater;
        public static float Water(Vector3 place)
        {
            if (onWater == null) onWater = (Func<Vector3, Vector3>)Delegate.CreateDelegate(typeof(Func<Vector3, Vector3>), MethodOf("WaterManager", "GetPositionOnWater"));
            return onWater(place).y;
        }
        /// <summary>All water of the map, for other threads. Null when it cannot be read. Then the game has to be asked for each place.</summary>
        public static Lakes Lakes()
        {
            try
            {
                var manager = Read(TypeOf("WaterManager"), null, "i"); if (IsGone(manager) || !(Read(manager, "registeredBlocks") is IEnumerable blocks)) return null; var all = new Lakes(); var origin = Origin;
                foreach (var o in blocks) if (o is Component c && c != null) { var t = c.transform; all.Add(U.V(t.position - origin), U.V(t.right), U.V(t.up), U.V(t.forward), U.V(t.lossyScale)); }
                return all;
            }
            catch (Exception e) { Plugin.Log.LogWarning("The water of the map cannot be read, so opening takes longer: " + e.Message); return null; }
        }
        public static float HighestWater
        {
            get
            {
                try { return Mathf.Max(0f, Value(MethodOf("WaterManager", "GetWaterBlocks").Invoke(null, null), "highestGlobalY")); }
                catch (Exception e) { Plugin.Log.LogWarning("Only the sea will splash: " + (e.InnerException ?? e).Message); return 0f; }
            }
        }

        /// <summary>The game's explosion for a warhead: "airEffect", "terrainEffect", "armorEffect", "waterSurfaceEffect", "underwaterEffect", or "fizzleEffect" when it was not armed.</summary>
        public static GameObject Blast(GameObject missileModel, string effect)
        {
            var m = missileModel != null && missile != null ? missileModel.GetComponent(missile) : null;
            return m != null && Read(Read(m, "warhead"), effect) is GameObject g && g != null ? g : null;
        }
        public static float Yield(GameObject missileModel) { var m = missileModel != null && missile != null ? missileModel.GetComponent(missile) : null; return m != null ? Value(m, "blastYield") : 0f; }

        private static int underClouds = -1, underAt = -1;
        /// <summary>The layer that the game draws just before its clouds, or -1 while there are none: then nobody draws it at all.</summary>
        public static int UnderClouds
        {
            get
            {
                if (underAt == Time.frameCount) return underClouds; underAt = Time.frameCount; underClouds = -1;
                var i = Read(level, null, "i"); int l = LayerMask.NameToLayer("PreCloud"); var c = MainCamera;
                if (l >= 0 && c != null && (c.cullingMask & 1 << l) != 0 && Read(i, "useVolumetricClouds") is bool on && on && Value(i, "conditions") > 0f) underClouds = l;
                return underClouds;
            }
        }
        /// <summary>What the player chose for the clouds in the game's graphics menu, for the log.</summary>
        public static string CloudQuality { get { if (!types.TryGetValue("PlayerSettings", out var t)) return "?"; var g = Read(t, null, "graphics"); return Read(g, "_volumetricClouds") is bool on && !on ? "simple" : Convert.ToString(Read(g, "_volumetricCloudQuality")); } }
        /// <summary>The camera effects of the game itself: its exposure, and the dark corners that it always has.</summary>
        public static object LookVolume => Read(cameras, CameraManager, "GetPostProcessVolume") is Component c && c != null ? c : null;
        public static int LookLayer => Read(cameras, CameraManager, "GetPostProcessVolume") is Component c && c != null ? c.gameObject.layer : 0;
        /// <summary>Reflections on metal are redrawn by the game about once a second, but not while time stands still.</summary>
        public static void RefreshReflections() { var p = Read(probes, null, "i"); if (!IsGone(p)) Read(p, "UpdateReflectionProbe"); }

        public static void RefreshCursor() => Read(cursor, null, "Refresh");
    }
}
