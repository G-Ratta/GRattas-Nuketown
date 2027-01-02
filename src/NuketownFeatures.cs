// Nuketown features: the code half of the Nuketown level mod.
//
// Adds the interactive bits the original map had, by attaching the game's own systems to the
// level's objects right after TubeKit finishes building the level (LevelHandle.Built):
//   - the porch lattices can be grabbed with a hand and climbed (kinematic Rigidbody + Interactable
//     + Climbable, with a hover collider on the game's InteractionTrigger layer - the setup the
//     game's own Meatmas tree uses),
//   - windows and other glass break when shot (NuketownBreakable on the glass),
//   - vehicles take a few hits and then explode: the game's own effect when it can be had, plus the
//     mod's own fireball, smoke and sparks, and the wreck stays where it is, turns black and smokes
//     (NuketownBreakable with a shared pool per vehicle; the truck and the school bus in the middle
//     of the street are left whole - the map needs them),
//   - the loose props break when shot or hit enough (NuketownBreakable; the object is destroyed),
//   - the fun spawns (menu Nuketown > Add Fun Spawns): the game's own grenades and pressure mines,
//     a little steel-target range, toys and loot to pick up, and orange barrels that explode when
//     shot (with a fireball, and they take the barrels next to them with them),
//   - the TV screens pop with sparks and go dark when shot,
//   - the props come down when they are damaged enough: a door needs its hinges shot out (hits
//     near a hinge edge count triple) and then falls off, a painting is knocked askew by the
//     first hit and drops on the next, a curtain tears off its rod, and a fence gate comes off
//     like a door; the map's other props are knocked about (NuketownHinged / NuketownKnockable):
//     mannequins topple and their heads pop off and roll, books scatter, gutters, vines,
//     antennas and light poles fall, hedges and ferns burst into leaves, transformers, sconces
//     and the electric box short out with sparks, the fridge, sofa, shelves, tables, trashcans
//     and telephone poles topple, the chickens, wine crates, pottery and flower pots scatter,
//     the clothesline drops, the swingset seats swing on their chains, and the door handles and
//     the roof vent spin off,
//   - the mannequin heads slowly turn to watch the player when they come near (NuketownWatcher),
//   - a car sounds its alarm and blinks two amber lights when first hit,
//   - a hidden red button on the TV stand starts the Nuketown nuke: a klaxon, a countdown, and a
//     blast at the middle of the map that takes everything breakable around it with it,
//   - the map itself reacts to bullets (NuketownWall on every piece): dust, and a mark that
//     depends on what the piece is made of - wood, plaster and the like get a jagged see-through
//     hole that lasts minutes, cut into the wall by the wall's own shader (Hidden/Nuketown/
//     HoleCut, shipped in nuketown-holes.bundle beside the DLL: the material discards the pixels
//     inside each hole's small cylinder, so the room or enemy behind the wall shows through -
//     and a hole can never open in another wall), while concrete, brick and metal get a chipped,
//     scuffed mark instead. The mark's size comes from the round's own caliber and shape (an
//     expanding round opens wider), hot (incendiary) rounds and blasts leave burn marks and
//     smoke, a breach lets bullets through for a few seconds, and small pieces (fences, single
//     wall segments) break off with debris. Each hole also gets a sleeve inside it, dressed in
//     the material of what was shot: its rim is the same jagged shape as the cut, it is cut
//     away by any hole punched over it, and it runs through every surface the hole cuts (the
//     last one along the shot), so a fence of boards at slightly different depths, or a wall's
//     far side, reads as one tunnel through the geometry. The cut reaches the pieces
//     right behind the hit (the wall's other face, so the hole goes through) and no farther,
//   - the game's own explosions (grenades, mines, rockets) and the mod's (barrels, vehicles, the
//     nuke) throw shrapnel holes, burn marks and smoke onto the walls around them,
//   - the invisible walls around the map are soft: bullets fly through them (the game's "air"
//     surface) and thrown things pass (they ignore every rigidbody that is not an enemy), while
//     the player and the enemies are still kept in.
//
// This file is compiled by TubeKit's build (profile Code: Own Source, Source Folder: ModSource)
// together with the generated ModInfo. Settings live in BepInEx\config\<guid>.cfg.
using System;
using System.Collections;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Configuration;
using Footlong;
using Footlong.Ballistics;
using Footlong.Content;
using HarmonyLib;
using TubeKit;
using Unity.Entities;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Gratta.NuketownFeatures
{
    [BepInPlugin(ModInfo.Guid, ModInfo.Name, ModInfo.Version)]
    [BepInDependency(TubeKitInfo.Guid, ModInfo.TubeKit)]
    public partial class NuketownPlugin : BaseUnityPlugin
    {
        internal static NuketownPlugin I;
        internal static TubeMod Mod;

        /// <summary>The levels this mod added (the self-test loads the first).</summary>
        internal static readonly List<LevelHandle> Levels = new List<LevelHandle>();

        /// <summary>What the last level build attached (the self-test checks these).</summary>
        internal static int CountLattices, CountWindows, CountVehicles, CountProps;

        internal static ConfigEntry<bool> ClimbableLattices;
        internal static ConfigEntry<bool> BreakableWindows;
        internal static ConfigEntry<bool> ExplodingVehicles;
        internal static ConfigEntry<bool> ScreenSky;
        internal static ConfigEntry<bool> PhysicsProps;
        internal static ConfigEntry<bool> GrabbableProps;
        internal static ConfigEntry<bool> BreakableProps;
        internal static ConfigEntry<float> WindowHealth;
        internal static ConfigEntry<float> VehicleHealth;
        internal static ConfigEntry<float> PropHealth;
        internal static ConfigEntry<float> DamagePerHit;

        internal static ConfigEntry<bool> ExplosiveBarrels;
        internal static ConfigEntry<bool> BreakableScreens;
        internal static ConfigEntry<bool> CreepyMannequins;
        internal static ConfigEntry<bool> CarAlarms;
        internal static ConfigEntry<bool> NukeButton;
        internal static ConfigEntry<bool> HingedProps;
        internal static ConfigEntry<bool> KnockableProps;

        internal static ConfigEntry<bool> WallEffects;
        internal static ConfigEntry<bool> WallBreach;
        internal static ConfigEntry<bool> WallDestruction;
        internal static ConfigEntry<float> WallHealth;
        internal static ConfigEntry<bool> SoftBounds;
        internal static ConfigEntry<float> HoleSeconds;
        internal static ConfigEntry<int> HoleLimit;

        /// <summary>What the last level build attached of the fun bits (the self-test checks these).</summary>
        internal static int CountBarrels, CountWatchers, CountWalls, CountSoftWalls;

        /// <summary>The come-down props of the last build: the hinged ones (doors, paintings,
        /// curtains, gates) and the knocked ones (mannequins, books, gutters, hedges, ...).</summary>
        internal static int CountHinged, CountKnockables;

        static GameShaderHold smokeShaderHold;
        static Material smokeMaterial;
        static Material fireMaterial;
        static Texture2D softPuff;

        /// <summary>The screen material the TVs draw the sky with (the bullet holes reuse it).</summary>
        internal static Material ScreenSkyMaterial;

        /// <summary>The hole shader from nuketown-holes.bundle beside the DLL: the wall's own
        /// material cuts each hole into itself (Hidden/Nuketown/HoleCut). Null when the bundle
        /// is missing or its shader cannot run here; the walls then chip instead of cutting.</summary>
        internal const string BundleFile = "nuketown-holes.bundle";
        internal const string HoleShaderName = "Hidden/Nuketown/HoleCut";
        internal static Shader HoleShader;
        static ModBundle holeBundle;

        static ExternalReference<VisualEffectDef> explosionVfx;
        static bool explosionVfxTried;

        /// <summary>The game's own sounds, from its content list, played through the game's sound
        /// system so its mixer and the player's sound settings apply. A build without one logs
        /// once and carries on.</summary>
        const string GlassShardSound = "{4d377670-589c-428d-b5ef-26816a052e6d}";       // event:/Sfx/Imp/Obj/imp_GlassShard
        const string VehicleExplosionSound = "{aa608190-ed64-45eb-8ecb-bf4e79c9f70c}"; // event:/Sfx/Explosive/Explosion/xpl_Barrel_Explosion_A
        const string CarAlarmSound = "{ac5ebc8a-30dd-4b55-b78e-5599e0722ae2}";         // event:/Sfx/UI/TAH/ui_tah_HoldStart_Alarm
        const string CountdownBeepSound = "{ce6da058-650f-4bbe-bf6b-a86c78fab909}";   // event:/Sfx/H3VR/Misc/GenericSwitch_Beep
        const string BigBlastSound = "{a80e4575-f7b2-4541-9b21-538f0601109a}";         // event:/Sfx/Wpn/Grenades/Explosions/xpl_Grenade_Explosion_E
        internal const string ConcreteDebrisSound = "{58382df2-95ad-4c31-a488-278d99c02434}";   // event:/Sfx/Destructible/dstr_ConcreteBlock
        internal const string WoodDebrisSound = "{7fc11a07-68e3-47c3-9831-ef807b316472}";       // event:/Sfx/Destructible/dstr_WoodClatter
        internal const string MetalDebrisSound = "{a55aa9b8-972f-415f-98ea-e061dc94be18}";      // event:/Sfx/Destructible/dstr_Metal_Clattery
        static bool soundWarned;
        static bool nukeRunning;

        /// <summary>The game's own fake-window shader: the one its level-4 windows/panels draw the
        /// sky with, driven by the game's own FakeSky script.</summary>
        const string ScreenShaderName = "Shader Graphs/FakeSkybox";
        static GameShaderHold screenShaderHold;
        static readonly List<MeshRenderer> swappedScreens = new List<MeshRenderer>();

        void Awake()
        {
            I = this;
            try
            {
                Mod = TubeMod.Register(this);

                ClimbableLattices = Config.Bind("Features", "ClimbableLattices", true,
                    "The porch lattices can be grabbed with a hand and climbed.");
                BreakableWindows = Config.Bind("Features", "BreakableWindows", true,
                    "Windows and glass break when shot.");
                ExplodingVehicles = Config.Bind("Features", "ExplodingVehicles", true,
                    "Vehicles break down into a black, smoking wreck after enough hits.");
                ScreenSky = Config.Bind("Features", "ScreenSky", true,
                    "The TV screens (the Screen material) draw the level's sky through the game's own " +
                    "FakeSkybox shader, as the game's fake windows do, and glitch when shot.");
                PhysicsProps = Config.Bind("Features", "PhysicsProps", true,
                    "Loose props (boxes, chairs, books, pots, and the like) become physics objects: " +
                    "push them, shoot them, knock them about.");
                GrabbableProps = Config.Bind("Features", "GrabbableProps", true,
                    "The loose props can be grabbed with a hand and thrown.");
                BreakableProps = Config.Bind("Features", "BreakableProps", true,
                    "The loose props break when shot or hit enough.");
                WindowHealth = Config.Bind("Features", "WindowHealth", 1f,
                    "Damage a window takes before it breaks (one bullet is 50 by default).");
                VehicleHealth = Config.Bind("Features", "VehicleHealth", 2000f,
                    "Damage a vehicle takes before it explodes (one bullet is 50 by default).");
                PropHealth = Config.Bind("Features", "PropHealth", 150f,
                    "Damage a loose prop takes before it breaks; the prop's size multiplies it " +
                    "(one bullet is 50 by default).");
                DamagePerHit = Config.Bind("Features", "DamagePerHit", 50f,
                    "Damage one bullet or melee hit deals to windows, vehicles and props.");

                ExplosiveBarrels = Config.Bind("Fun", "ExplosiveBarrels", true,
                    "The orange barrels (from the fun spawns) explode when shot.");
                BreakableScreens = Config.Bind("Fun", "BreakableScreens", true,
                    "The TV screens pop with sparks and go dark when shot.");
                CreepyMannequins = Config.Bind("Fun", "CreepyMannequins", true,
                    "The mannequin heads slowly turn to watch the player when they come near.");
                CarAlarms = Config.Bind("Fun", "CarAlarms", true,
                    "A car sounds its alarm and blinks two amber lights when first hit.");
                NukeButton = Config.Bind("Fun", "NukeButton", true,
                    "A hidden red button on the TV stand starts the Nuketown nuke.");
                HingedProps = Config.Bind("Fun", "HingedProps", true,
                    "Doors, paintings and curtains come down when shot enough: a door needs its " +
                    "hinges shot out (hits near a hinge edge count triple), a painting is knocked " +
                    "askew by the first hit and falls on the next, a curtain tears off its rod.");
                KnockableProps = Config.Bind("Fun", "KnockableProps", true,
                    "The map's other props react to bullets: mannequins topple, books scatter, " +
                    "gutters, vines, antennas and light poles fall, hedges burst into leaves, and " +
                    "transformers short out with sparks.");
                WallEffects = Config.Bind("Fun", "WallEffects", true,
                    "Bullets kick dust off the map's walls and floors, and a small see-through " +
                    "hole opens where a wall was hit.");
                WallBreach = Config.Bind("Fun", "WallBreach", true,
                    "A wall that is shot wears the game's thin drywall surface for a few seconds, " +
                    "so bullets go through it, then gets its own surface back.");
                WallDestruction = Config.Bind("Fun", "WallDestruction", true,
                    "Small pieces of the map (fences, single wall segments) break when shot enough.");
                WallHealth = Config.Bind("Fun", "WallHealth", 600f,
                    "Damage a small piece of the map takes before it breaks.");
                SoftBounds = Config.Bind("Fun", "SoftBounds", true,
                    "The invisible walls around the map let bullets and thrown things through; " +
                    "only players and enemies are kept in.");
                HoleSeconds = Config.Bind("Fun", "HoleSeconds", 120f,
                    "How long a bullet hole stays open, in seconds.");
                HoleLimit = Config.Bind("Fun", "HoleLimit", 100,
                    "How many bullet holes one wall keeps at once.");

                // the hole shader: a hole is cut into the wall itself, so it can never cut a
                // wall behind it. It ships in the bundle beside the DLL; without it (or on a PC
                // that cannot run it) the pieces chip instead of opening a hole.
                holeBundle = Mod.Bundles.Load(BundleFile, HoleShaderName);
                if (holeBundle.Status.IsAvailable)
                {
                    HoleShader = holeBundle.Shader(HoleShaderName);
                    Mod.Log.Info("Nuketown walls: the hole shader is loaded from " + BundleFile + ".");
                }
                else
                {
                    Mod.Log.Warning("Nuketown walls: the hole shader is off (" + holeBundle.Status.Reason +
                                    "). Walls chip instead of showing a hole.");
                }
                Mod.Log.Info("Nuketown features: hole build v7 (round holes the size of the round, " +
                             "jagged ones for shotguns and blasts, soot laid on the surface; doors, " +
                             "paintings and curtains come down, the other props are knocked about, " +
                             "the mannequin heads pop off and the swings swing).");

                // the game's own explosions (grenades, mines, rockets), patched: their shrapnel
                // marks the walls around them. A game update that moves them turns this off with
                // one warning, and nothing else of the mod changes.
                Mod.TryPatch("Explosion walls", NuketownExplosionPatch.Apply);

                // what the generated plugin did: read the package, offer it at the VendO, list its levels
                var items = Mod.Items.LoadPackage("items");
                if (!items.Status.IsAvailable)
                {
                    Mod.Log.Error("Nuketown: cannot read its package: " + items.Status.Reason);
                    return;
                }
                Mod.Vendo.AddPackage(items);
                var levels = Mod.Levels.AddPackage(items);
                if (!levels.Status.IsAvailable)
                {
                    Mod.Log.Error("Nuketown: cannot read its levels: " + levels.Status.Reason);
                    return;
                }
                foreach (var level in levels.Levels)
                {
                    level.Built += OnLevelBuilt;
                    level.Unloaded += OnLevelUnloaded;
                }
                Levels.Clear();
                Levels.AddRange(levels.Levels);
#if !RELEASE
                AddSelfTests();
#endif
                Mod.Log.Info("Nuketown features ready: lattices " + ClimbableLattices.Value +
                             ", windows " + BreakableWindows.Value +
                             ", vehicles " + ExplodingVehicles.Value + " (" + levels.Levels.Count + " level(s))");
            }
            catch (Exception e)
            {
                Logger.LogError("Nuketown features failed to start: " + e);
            }
        }

        void OnLevelBuilt(LevelHandle handle)
        {
            try
            {
                Apply();
            }
            catch (Exception e)
            {
                Mod.Log.Error("Nuketown features: " + e);
            }
        }

        void OnLevelUnloaded(LevelHandle handle)
        {
            explosionVfx = default;
            explosionVfxTried = false;
            smokeMaterial = null;
            fireMaterial = null;
            if (smokeShaderHold != null)
            {
                smokeShaderHold.Release();
                smokeShaderHold = null;
            }
            if (screenShaderHold != null)
            {
                screenShaderHold.Release();
                screenShaderHold = null;
            }
            swappedScreens.Clear();
            wallPieces.Clear();
        }

        // the level's objects exist by now; the builder made "Nuketown Map" and "Nuketown Props".
        // The level names its objects after the source entity (prop_static_22283), so what an object
        // IS has to come from its mesh and its materials too - and a vehicle is a group of objects
        // (its body, glass and wheels came as separate source entities) that sit together.
        void Apply()
        {
            if (FindRoot("Nuketown Map") == null && FindRoot("Nuketown Props") == null)
            {
                Mod.Log.Warning("Nuketown features: the level's objects were not found; nothing to do.");
                return;
            }

            var carObjects = new List<Transform>();
            var windowObjects = new List<Transform>();
            var latticeObjects = new List<Transform>();
            var latticeProbes = new List<Collider>();
            foreach (var t in LevelTransforms())
            {
                var go = t.gameObject;
                if (!go.activeInHierarchy) continue;
                var mr = go.GetComponent<MeshRenderer>();
                if (mr == null) continue;
                string key = KeyFor(t, mr);
                if (IsVehicle(key)) carObjects.Add(t);
                else if (IsWindow(key)) windowObjects.Add(t);
                else if (key.Contains("lattice") || IsClimbName(go.name)) latticeObjects.Add(t);
            }

            int lattices = 0, windows = 0, vehicles = 0, parts = 0, props = 0;

            int leftWhole = 0;
            if (ExplodingVehicles.Value)
            {
                FindExplosionVfx();
                foreach (var group in Cluster(carObjects, 1.0f))
                {
                    // the truck and the school bus in the middle of the street are landmarks: they
                    // never break down, whatever hits them
                    bool whole = false;
                    foreach (var t in group)
                    {
                        var mr = t.GetComponent<MeshRenderer>();
                        if (mr != null && IsIndestructible(KeyFor(t, mr)))
                        {
                            whole = true;
                            break;
                        }
                    }
                    if (whole)
                    {
                        leftWhole++;
                        continue;
                    }

                    var groupParts = new List<NuketownBreakable>();
                    Vector3 center = Vector3.zero;
                    foreach (var t in group)
                    {
                        center += t.position;
                        var b = t.gameObject.AddComponent<NuketownBreakable>();
                        b.Health = VehicleHealth.Value;
                        b.DamagePerHit = DamagePerHit.Value;
                        groupParts.Add(b);
                        parts++;
                    }
                    center /= group.Count;
                    var pool = groupParts;
                    Vector3 at = center;
                    foreach (var b in groupParts)
                        b.OnBreak += () => BreakVehicle(at, pool);
                    vehicles++;
                    if (CarAlarms.Value)
                    {
                        bool alarmed = false;
                        foreach (var b in groupParts)
                            b.OnDamaged += () =>
                            {
                                if (alarmed) return;
                                alarmed = true;
                                AlarmVehicle(at);
                            };
                    }
                }
            }

            if (BreakableWindows.Value)
            {
                foreach (var t in windowObjects)
                {
                    var go = t.gameObject;
                    var b = go.AddComponent<NuketownBreakable>();
                    b.Health = WindowHealth.Value;
                    b.DamagePerHit = DamagePerHit.Value;
                    b.OnBreak += () => BreakWindow(go);
                    windows++;
                }
            }

            if (ClimbableLattices.Value)
            {
                foreach (var t in latticeObjects)
                {
                    var go = t.gameObject;
                    if (go.GetComponent<Climbable>() != null) continue;

                    // the game's own grab setup (its Meatmas tree does exactly this): a kinematic
                    // rigidbody carries the Interactable - the hand's hover needs the collider's
                    // attachedRigidbody to hold it, and the grab reads its worldCenterOfMass - and
                    // the collider the hover sphere finds must be on the InteractionTrigger layer,
                    // or the hand never sees it
                    var rb = go.GetComponent<Rigidbody>();
                    if (rb == null) rb = go.AddComponent<Rigidbody>();
                    rb.isKinematic = true;
                    rb.useGravity = false;
                    rb.automaticCenterOfMass = false;
                    rb.automaticInertiaTensor = false;
                    var inter = go.AddComponent<Interactable>();
                    go.AddComponent<Climbable>();

                    // the visible mesh keeps its own layer (the cameras may not draw layer 7), so the
                    // hover volume is a separate child: a padded box as a trigger - it never blocks
                    // the hand, and the hand's 8 cm hover sphere then reaches it from about 18 cm
                    // away, which a hand in a headset can actually hit. A map material can cover
                    // many separate pieces at once, so a piece too big to box keeps its own collider
                    // as the hover volume instead
                    var mf = go.GetComponent<MeshFilter>();
                    bool haveMesh = mf != null && mf.sharedMesh != null;
                    Bounds mb = haveMesh ? mf.sharedMesh.bounds : new Bounds(Vector3.zero, Vector3.one);

                    // the hover volume: a padded box as a trigger, easy to hover from about 18 cm
                    // and it never blocks the hand; a map material can cover many separate pieces
                    // at once, so a piece too big to box keeps its own collider as the hover volume
                    if (haveMesh && mb.extents.magnitude <= 4f)
                    {
                        var hover = new GameObject("grab collider");
                        hover.layer = InteractionTriggerLayer;
                        hover.transform.SetParent(go.transform, false);
                        var box = hover.AddComponent<BoxCollider>();
                        box.center = mb.center;
                        box.size = mb.size + new Vector3(0.2f, 0.2f, 0.2f);
                        box.isTrigger = true;
                        latticeProbes.Add(box);
                    }
                    else
                    {
                        var own = go.GetComponent<Collider>();
                        if (own != null) latticeProbes.Add(own);
                    }

                    // no grab points on purpose: with a grab point the game tries to pose the hand
                    // to the point's hand-pose asset, and a point without one mangles the hand and
                    // pulls the player to the point. Grabbing with no point - the way the game's own
                    // Meatmas tree is grabbed - keeps the hand neutral and holds the palm exactly
                    // where it grabbed, so there is nothing to snap to
                    lattices++;
                }
            }

            int propBreaks = 0;
            if (PhysicsProps.Value)
            {
                foreach (var t in LevelTransforms())
                {
                    var go = t.gameObject;
                    if (!go.activeInHierarchy) continue;
                    var mr = go.GetComponent<MeshRenderer>();
                    if (mr == null) continue;
                    if (go.GetComponent<Rigidbody>() != null) continue;
                    // a part of a prop that already became physical: it moves with its parent
                    if (go.GetComponentInParent<Rigidbody>() != null) continue;
                    if (!IsLooseProp(KeyFor(t, mr))) continue;
                    if (!MakePhysical(go)) continue;
                    props++;
                    if (go.GetComponent<NuketownBreakable>() != null) propBreaks++;
                }
            }

            // the props that come down when they are damaged enough: doors, paintings and
            // curtains hang and fall; mannequins, books, gutters, hedges and the rest are
            // knocked about. A part of a prop that already carries one (a door's end piece, a
            // baked mannequin body) only forwards its hits to the root, so a hit anywhere counts.
            int hinged = 0, knockables = 0;
            if (HingedProps.Value || KnockableProps.Value)
            {
                foreach (var t in LevelTransforms())
                {
                    var go = t.gameObject;
                    if (!go.activeInHierarchy) continue;
                    var mr = go.GetComponent<MeshRenderer>();
                    if (mr == null) continue;
                    if (go.GetComponent<Collider>() == null) continue;
                    if (go.GetComponent<Rigidbody>() != null) continue;
                    if (go.GetComponentInParent<Rigidbody>() != null) continue;
                    if (go.GetComponent<NuketownHinged>() != null || go.GetComponent<NuketownKnockable>() != null) continue;
                    string key = KeyFor(t, mr);
                    if (IsVehicle(key) || IsWindow(key)) continue;
                    string kind = ComeDownKind(key);
                    if (kind == null) continue;
                    bool hanging = IsHanging(kind);
                    if (hanging ? !HingedProps.Value : !KnockableProps.Value) continue;
                    if (!AttachComeDown(t, kind, key)) continue;
                    if (hanging) hinged++;
                    else knockables++;
                }
            }

            int watchers = 0;
            if (CreepyMannequins.Value)
            {
                foreach (var t in LevelTransforms())
                {
                    var go = t.gameObject;
                    if (!go.activeInHierarchy) continue;
                    string n = go.name.ToLowerInvariant();
                    if (!n.Contains("head") || n.Contains("headtop")) continue;
                    if (go.GetComponent<MeshRenderer>() == null) continue;
                    if (go.GetComponent<NuketownWatcher>() != null) continue;
                    go.AddComponent<NuketownWatcher>();
                    watchers++;
                }
            }

            int walls = 0, weak = 0, solid = 0;
            if (WallEffects.Value || WallBreach.Value || WallDestruction.Value)
            {
                foreach (var t in LevelTransforms())
                {
                    var go = t.gameObject;
                    if (!go.activeInHierarchy) continue;
                    var mr = go.GetComponent<MeshRenderer>();
                    if (mr == null) continue;
                    if (go.GetComponent<Collider>() == null) continue;
                    if (go.GetComponent<NuketownBreakable>() != null) continue;
                    if (go.GetComponent<NuketownWall>() != null) continue;
                    if (go.GetComponentInParent<Rigidbody>() != null) continue;
                    string key = KeyFor(t, mr);
                    if (IsVehicle(key) || IsWindow(key)) continue;
                    // a prop that comes down on its own (a door, a painting, a mannequin...) keeps
                    // its bullet marks but never shatters or wears the drywall surface: its own
                    // come-down decides what happens when it is damaged enough
                    bool comeDown = go.GetComponent<NuketownHinged>() != null ||
                                    go.GetComponent<NuketownKnockable>() != null;
                    var w = go.AddComponent<NuketownWall>();
                    var size = mr.bounds.size;
                    float maxDim = Mathf.Max(size.x, Mathf.Max(size.y, size.z));
                    w.Breakable = !comeDown && maxDim <= 10f;
                    w.Health = WallHealth.Value * Mathf.Clamp(maxDim / 4f, 0.5f, 3f);
                    w.DamagePerHit = DamagePerHit.Value;
                    w.Effects = WallEffects.Value;
                    w.Breach = WallBreach.Value && !comeDown;
                    w.Destruction = WallDestruction.Value && !comeDown;
                    w.Weak = IsWeakMaterial(key);
                    w.Rend = mr;
                    NuketownPlugin.RegisterWall(w);
                    if (w.Weak) weak++;
                    else solid++;
                    walls++;
                }
            }

            CountLattices = lattices;
            CountWindows = windows;
            CountVehicles = vehicles;
            CountProps = props;
            CountWatchers = watchers;
            CountWalls = walls;
            CountHinged = hinged;
            CountKnockables = knockables;
            Mod.Log.Info("Nuketown features: " + lattices + " climbable lattice(s) (grab layer " +
                         InteractionTriggerLayer + " " + LayerMask.LayerToName(InteractionTriggerLayer) + "), " +
                         windows + " breakable window(s), " + vehicles + " vehicle(s) with " + parts + " parts (" +
                         leftWhole + " left whole: the truck and the school bus), " +
                         props + " loose prop(s) made physical (" + propBreaks + " breakable), " +
                         hinged + " hinged prop(s) (doors, paintings, curtains), " +
                         knockables + " knockable prop(s) (mannequins, books, gutters, hedges, ...), " +
                         watchers + " watching mannequin head(s), " +
                         walls + " bullet-reactive map piece(s) (" + weak + " weak, " + solid +
                         " solid, the hole shader is " + (HoleShader != null ? "on" : "off") + ").");

            // the fun spawns' barrels may be placed a moment after the build: look for them
            if (ExplosiveBarrels.Value)
                StartCoroutine(BarrelWatch());
            if (NukeButton.Value)
                SetupNukeButton();
            if (SoftBounds.Value)
                StartCoroutine(SoftBoundsWatch());

            if (ScreenSky.Value)
                SetupScreenSky();

            // the hands may exist only after the level is built, so the grab layer is verified (and
            // corrected if this build's hands look at another layer) a moment later
            if (latticeProbes.Count > 0)
                StartCoroutine(ClimbProbe(latticeProbes));
        }

        /// <summary>The surfaces using the port's "Screen" material (the TVs) draw the level's own
        /// sky through the game's FakeSkybox shader - the one its level-4 fake windows use - with
        /// the level's sky cubemap, and carry the game's own FakeSky script so hits glitch them.</summary>
        void SetupScreenSky()
        {
            swappedScreens.Clear();
            try
            {
                var screens = new List<MeshRenderer>();
                var seen = new HashSet<int>();
                // every object of the level - the sky dome and the other screen surfaces can sit at
                // the level's top level, not under the map/props roots
                var scene = SceneManager.GetActiveScene();
                foreach (var root in scene.GetRootGameObjects())
                {
                    foreach (var mr in root.GetComponentsInChildren<MeshRenderer>(true))
                        if (mr != null && HasScreenMaterial(mr) && seen.Add(mr.GetInstanceID()))
                            screens.Add(mr);
                }
                // and anything the scene scan missed, from wherever it hangs
                foreach (var mr in Resources.FindObjectsOfTypeAll<MeshRenderer>())
                    if (mr != null && HasScreenMaterial(mr) && seen.Add(mr.GetInstanceID()))
                        screens.Add(mr);
                if (screens.Count == 0)
                {
                    Mod.Log.Info("Nuketown screens: no surface uses the Screen material in this build.");
                    return;
                }
                var shader = Mod.Bundles.GameShader(ScreenShaderName);
                if (shader == null)
                {
                    screenShaderHold = Mod.Bundles.HoldGameShader(ScreenShaderName);
                    shader = screenShaderHold != null ? screenShaderHold.Shader : null;
                }
                if (shader == null)
                {
                    Mod.Log.Warning("Nuketown screens: the game's '" + ScreenShaderName + "' shader was not found; the screens keep their own look.");
                    return;
                }
                var material = new Material(shader) { name = "Nuketown Screen Sky" };
                ScreenSkyMaterial = material;
                material.SetColor("_Color", Color.white);
                material.SetFloat("_Fog", 1f);
                material.SetFloat("_Rotation", 0f);
                var cube = SkyCubemap();
                if (cube != null)
                    material.SetTexture("_Cubemap", cube);
                else
                    Mod.Log.Warning("Nuketown screens: the level's sky cubemap was not found; the screens show the shader's own look.");
                foreach (var mr in screens)
                {
                    var mats = mr.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++)
                        if (mats[i] != null && IsScreenName(mats[i].name))
                            mats[i] = material;
                    mr.sharedMaterials = mats;
                    if (mr.gameObject.GetComponent<FakeSky>() == null)
                        mr.gameObject.AddComponent<FakeSky>();
                    swappedScreens.Add(mr);
                    if (BreakableScreens.Value && mr.gameObject.GetComponent<NuketownBreakable>() == null)
                    {
                        var b = mr.gameObject.AddComponent<NuketownBreakable>();
                        b.Health = 1f;
                        b.DamagePerHit = DamagePerHit.Value;
                        var go = mr.gameObject;
                        b.OnBreak += () => BreakScreen(go);
                    }
                }
                Mod.Log.Info("Nuketown screens: " + swappedScreens.Count + " surface(s) draw the " +
                    (cube != null ? "level's sky" : "fake skybox") + " (the game's own shader and script).");
            }
            catch (Exception e)
            {
                Mod.Log.Warning("Nuketown screens: " + e.Message);
            }
        }

        /// <summary>True, the material is the port's "Screen" (the material the TVs wear).</summary>
        static bool IsScreenName(string name)
        {
            return string.Equals(name, "Screen", StringComparison.OrdinalIgnoreCase);
        }

        static bool HasScreenMaterial(MeshRenderer mr)
        {
            foreach (var m in mr.sharedMaterials)
                if (m != null && IsScreenName(m.name))
                    return true;
            return false;
        }

        /// <summary>The level's own sky cubemap, off the skybox TubeKit set, or null.</summary>
        static Texture SkyCubemap()
        {
            var sky = RenderSettings.skybox;
            if (sky == null)
                return null;
            foreach (var prop in new[] { "_Tex", "_Cubemap", "_MainTex" })
            {
                var t = sky.GetTexture(prop);
                if (t is Cubemap)
                    return t;
            }
            return null;
        }

        /// <summary>For the self-test: the game's fake-window shader and the level's sky cubemap are
        /// in reach, and every Screen surface drew them.</summary>
        internal static bool ScreenSkyOk(out string detail)
        {
            bool shaderFound = Mod.Bundles.GameShader(ScreenShaderName) != null;
            bool cubeFound = SkyCubemap() != null;
            bool allSwapped = true;
            foreach (var mr in swappedScreens)
            {
                if (mr == null)
                    continue;
                // a surface can carry several materials (the sky dome wears its shell and the
                // screen): one of them being the swapped sky material is what counts
                bool swapped = false;
                foreach (var m in mr.sharedMaterials)
                {
                    if (m != null && m.shader != null && m.shader.name.Contains("FakeSkybox") && m.GetTexture("_Cubemap") != null)
                    {
                        swapped = true;
                        break;
                    }
                }
                if (!swapped)
                {
                    allSwapped = false;
                    break;
                }
            }
            detail = "the game's FakeSkybox shader " + (shaderFound ? "is reachable" : "is MISSING") +
                ", the level's sky cubemap " + (cubeFound ? "was found" : "is MISSING") +
                ", " + swappedScreens.Count + " Screen surface(s) draw it" +
                (allSwapped ? "" : " (one did not take it)");
            return shaderFound && cubeFound && allSwapped;
        }

        /// <summary>Checks - a moment after the level is built - that the player's hands really look at
        /// the layer the grab colliders are on (correcting the layer if this build's hands look
        /// elsewhere), then watches every hand that comes near a lattice and logs what the hand sees,
        /// so a failed climb says exactly where it breaks.</summary>
        IEnumerator ClimbProbe(List<Collider> probes)
        {
            InteractionHand hand = FindObjectOfType<InteractionHand>();
            for (int i = 0; i < 20 && hand == null; i++)
            {
                yield return new WaitForSeconds(0.25f);
                hand = FindObjectOfType<InteractionHand>();
            }
            if (hand == null)
            {
                Mod.Log.Warning("Nuketown climb: no hand found to check the grab layer against (desktop run); checking the grab volumes directly");
            }
            else
            {
                int mask = hand.HoverMask.value;
                var names = new List<string>();
                for (int i = 0; i < 32; i++)
                    if ((mask & (1 << i)) != 0)
                        names.Add(i + " " + LayerMask.LayerToName(i));
                Mod.Log.Info("Nuketown climb: hand hover mask 0x" + mask.ToString("x8") + " [" + string.Join("; ", names.ToArray()) +
                             "], hover radius " + hand.HoverRadius.ToString("0.###"));

                if ((mask & (1 << InteractionTriggerLayer)) == 0)
                {
                    // this build's hands do not look at the InteractionTrigger layer: use a layer they
                    // do look at, the one the game's own grabbables (belt slots, items) put their
                    // colliders on
                    int best = -1, bestCount = 0;
                    var counts = new Dictionary<int, int>();
                    foreach (var inter in FindObjectsOfType<Interactable>())
                    {
                        if (inter == null || inter.GetComponent<Climbable>() != null) continue;
                        foreach (var c in inter.GetComponentsInChildren<Collider>())
                        {
                            if (c == null) continue;
                            int l = c.gameObject.layer;
                            if ((mask & (1 << l)) == 0) continue;
                            int n;
                            counts.TryGetValue(l, out n);
                            counts[l] = n + 1;
                            if (n + 1 > bestCount)
                            {
                                bestCount = n + 1;
                                best = l;
                            }
                        }
                    }
                    if (best >= 0)
                    {
                        Mod.Log.Info("Nuketown climb: layer " + InteractionTriggerLayer + " is not in the hand's mask; " +
                                     "moved the grab colliders to layer " + best + " " + LayerMask.LayerToName(best) +
                                     " (what " + bestCount + " collider(s) of the game's own grabbables use)");
                        foreach (var c in probes)
                            if (c != null) c.gameObject.layer = best;
                    }
                    else
                    {
                        Mod.Log.Warning("Nuketown climb: the hand's mask holds no grabbable layer to copy; kept layer " +
                                        InteractionTriggerLayer);
                    }
                }
            }

            // the decisive test: the same query the hand runs, at a grab collider - run even without
            // hands (desktop), so it says whether the volume is really in the physics world
            if (probes.Count > 0 && probes[0] != null)
            {
                var probe = probes[0];
                var buffer = new Collider[32];
                int probeMask = hand != null ? hand.HoverMask.value : ~0;
                Bounds b = probe.bounds;
                int found = Physics.OverlapSphereNonAlloc(b.center, b.extents.magnitude + 0.1f, buffer,
                                                          probeMask, QueryTriggerInteraction.Collide);
                var who = new List<string>();
                bool selfFound = false, entityFound = false;
                for (int i = 0; i < found && i < buffer.Length; i++)
                {
                    if (buffer[i] == null) continue;
                    if (buffer[i] == probe) selfFound = true;
                    if (buffer[i] != probe && probe.transform.parent != null && buffer[i].transform.parent == probe.transform.parent)
                        entityFound = true;
                    who.Add(buffer[i].gameObject.name + " L" + buffer[i].gameObject.layer);
                }
                Mod.Log.Info("Nuketown climb: the query at the grab collider (mask 0x" + probeMask.ToString("x8") + ") finds " +
                             found + " collider(s): " + (who.Count > 0 ? string.Join(", ", who.ToArray()) : "(nothing)"));
                Mod.Log.Info("Nuketown climb: grab collider active=" + probe.gameObject.activeInHierarchy +
                             " enabled=" + probe.enabled + " layer=" + probe.gameObject.layer +
                             " trigger=" + probe.isTrigger + " inResults=" + selfFound +
                             "; the lattice's collider inResults=" + entityFound);

                // what colliders the lattice itself carries, and whether the hand's query accepts them
                if (probe.transform.parent != null)
                {
                    var own = new List<string>();
                    foreach (var c in probe.transform.parent.GetComponents<Collider>())
                    {
                        if (c == null) continue;
                        var rb2 = c.attachedRigidbody;
                        var ia = rb2 != null ? rb2.GetComponent<Interactable>() : null;
                        own.Add(c.GetType().Name + " L" + c.gameObject.layer +
                                (rb2 == null ? " noRigidbody" : ia == null ? " noInteractable" : " ready"));
                    }
                    Mod.Log.Info("Nuketown climb: the lattice's own collider(s): " +
                                 (own.Count > 0 ? string.Join(", ", own.ToArray()) : "none"));
                }
            }

            // the watch loop is off now that climbing works - it filled the log; the one-shot
            // diagnostic lines above are enough
            float until = Time.realtimeSinceStartup;
            float nextBeat = float.MaxValue;
            while (Time.realtimeSinceStartup < until && probes.Count > 0 && probes[0] != null)
            {
                yield return new WaitForSeconds(1.5f);
                var hands = FindObjectsOfType<InteractionHand>();
                float nearest = 999f;
                foreach (var h in hands)
                {
                    if (h == null) continue;
                    Collider near = null;
                    float nd = 999f;
                    foreach (var c in probes)
                    {
                        if (c == null || c.gameObject == null) continue;
                        float d = Vector3.Distance(h.HoverPosition, c.ClosestPoint(h.HoverPosition));
                        if (d < nd)
                        {
                            nd = d;
                            near = c;
                        }
                    }
                    if (nd < nearest) nearest = nd;
                    if (nd > 1.2f) continue;
                    var buffer = new Collider[16];
                    int n = Physics.OverlapSphereNonAlloc(h.HoverPosition, h.HoverRadius, buffer, h.HoverMask, QueryTriggerInteraction.Collide);
                    var who = new List<string>();
                    for (int i = 0; i < n && i < buffer.Length; i++)
                    {
                        if (buffer[i] == null) continue;
                        var rb2 = buffer[i].attachedRigidbody;
                        var ia = rb2 != null ? rb2.GetComponent<Interactable>() : null;
                        who.Add(buffer[i].gameObject.name + " L" + buffer[i].gameObject.layer +
                                (rb2 == null ? " noRB" : ia == null ? " noInt" : " grabReady"));
                    }
                    string at = near != null
                              ? (near.gameObject.name == "grab collider" && near.transform.parent != null
                                 ? near.transform.parent.name : near.gameObject.name)
                              : "?";
                    Mod.Log.Info("Nuketown climb watch: " + h.name + " at " + at + " dist=" + nd.ToString("0.00") +
                                 "m hoverInteractable=" + (h.HoveringInteractable != null ? h.HoveringInteractable.name : "none") +
                                 " holding=" + (h.HoldingInteractable != null ? h.HoldingInteractable.name : "none") +
                                 " query found " + n + ": " + (who.Count > 0 ? string.Join(", ", who.ToArray()) : "nothing"));
                }
                if (Time.realtimeSinceStartup >= nextBeat)
                {
                    nextBeat = Time.realtimeSinceStartup + 30f;
                    Mod.Log.Info("Nuketown climb watch: watching, " + hands.Length + " hand(s) in the level, nearest " +
                                 (nearest < 999f ? nearest.ToString("0.0") + " m from a lattice" : "unknown"));
                }
                foreach (var c in probes)
                {
                    if (c == null) continue;
                    var climb = c.GetComponentInParent<Climbable>();
                    if (climb != null && climb.IsBeingHeld)
                        Mod.Log.Info("Nuketown climb watch: " + climb.name + " IS BEING HELD");
                }
            }
        }

        internal static GameObject FindRoot(string name)
        {
            foreach (var root in SceneManager.GetActiveScene().GetRootGameObjects())
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                    if (t.name == name) return t.gameObject;
            return null;
        }

        /// <summary>Every object of the loaded level (under the builder's two roots).</summary>
        internal static IEnumerable<Transform> LevelTransforms()
        {
            foreach (var name in new[] { "Nuketown Props", "Nuketown Map" })
            {
                var root = FindRoot(name);
                if (root == null) continue;
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                    yield return t;
            }
        }

        /// <summary>What an object is, for matching: its name, its mesh's name and its material
        /// names, all in one lower-case string (the level keeps all three).</summary>
        internal static string KeyFor(Transform t, MeshRenderer mr)
        {
            var sb = new System.Text.StringBuilder(t.name.Length + 96);
            sb.Append(t.name);
            var mf = t.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null)
                sb.Append(' ').Append(mf.sharedMesh.name);
            if (mr != null)
            {
                var mats = mr.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                    if (mats[i] != null)
                        sb.Append(' ').Append(mats[i].name);
            }
            return sb.ToString().ToLowerInvariant();
        }

        static readonly string[] VehicleTokens =
        {
            "t5_veh", "schoolbus", "police", "m35", "movingtruck", "tiara", "dust_300d", "hmmwv",
            "truck001c", "flatbed", "vehicle_glass",
        };

        /// <summary>The layer the game puts its own grab colliders on (its Meatmas tree code sets 7
        /// by hand): the hand's hover sphere only looks at this layer, never at the level's own.</summary>
        const int InteractionTriggerLayer = 7;

        /// <summary>Map pieces the player asked to be climbable, by their exact level name (map
        /// objects are named after their material, with a position suffix for single pieces).</summary>
        static readonly string[] ClimbNames =
        {
            "CASTLE_WOODFLOOR01",
            "maps_de_nuketown_v2_de_season_woodseason_-730_-286_-321",
        };

        static bool IsClimbName(string name)
        {
            for (int i = 0; i < ClimbNames.Length; i++)
                if (name.Equals(ClimbNames[i], StringComparison.OrdinalIgnoreCase) ||
                    name.StartsWith(ClimbNames[i] + ".", StringComparison.OrdinalIgnoreCase))
                    return true;
            return false;
        }

        /// <summary>Materials a bullet cuts a see-through hole in: wood, plaster and the like.
        /// Everything over a hard substrate (concrete, brick, metal) only chips.</summary>
        static readonly string[] StrongTokens =
        {
            "concrete", "crete", "brick", "stone", "rock", "metal", "steel", "tile", "asphalt",
            "road", "blacktop", "ibeam", "i-beam", "iron", "cement", "granite", "marble",
        };

        internal static bool IsWeakMaterial(string key)
        {
            for (int i = 0; i < StrongTokens.Length; i++)
                if (key.Contains(StrongTokens[i])) return false;
            return true;
        }

        static readonly string[] WindowTokens =
        {
            "window_uban", "glass01", "glass",
        };

        static bool ContainsAny(string key, string[] tokens)
        {
            for (int i = 0; i < tokens.Length; i++)
                if (key.Contains(tokens[i]))
                    return true;
            return false;
        }

        static bool IsVehicle(string key)
        {
            return ContainsAny(key, VehicleTokens);
        }

        /// <summary>The vehicles the map cannot lose: the truck (prop_static_22374) and the school
        /// bus (prop_dynamic_23923) in the middle of the street are landmarks, so they never explode.
        /// Matched by their level names and by the names of their meshes and materials.</summary>
        static readonly string[] IndestructibleTokens = { "schoolbus", "movingtruck", "prop_static_22374", "prop_dynamic_23923" };

        static bool IsIndestructible(string key)
        {
            return ContainsAny(key, IndestructibleTokens);
        }

        static bool IsWindow(string key)
        {
            return ContainsAny(key, WindowTokens);
        }

        /// <summary>The loose props: small things that should move (the same list the level's fix
        /// script uses to give them their game surfaces).</summary>
        static readonly string[] LoosePropTokens =
        {
            "cardboard_boxes", "physics_trash", "patio_chair", "nuke_chair", "office_chair",
            "chair_plastic", "chair_office2", "hotel_chair001", "interiors_books", "campus_books",
            "misc_pan-2", "misc_tea_pot", "paintbucket01", "bucket_tools", "aztec_pottery",
            "bicycle", "interiors_toaster", "office_lamp_1970", "cs_office_phone", "cs_office_microwave",
            "toolbox_small", "office_binder", "shelves_stuff", "campus_shelf_items", "mattress02",
            "hardwareitems01", "flower_pot_a", "desk_deco",
        };

        static bool IsLooseProp(string key)
        {
            return ContainsAny(key, LoosePropTokens);
        }

        // ---- the props that come down when they are damaged enough ----
        //
        // The level names props after their source entity (prop_static_22283), so what a prop IS
        // has to come from its mesh and its materials too (KeyFor): the mesh names carry the
        // model path (inferno_door_single_model, wood_fence_door_model, picture1.smd, ...) and
        // the materials carry the prop texture name (inferno_single_door, picture1, ...).

        /// <summary>Doors: they hang on their hinges and fall off when damaged enough.</summary>
        static readonly string[] DoorTokens =
        {
            "inferno_door_single", "inferno_single_door", "wood_fence_door",
        };

        /// <summary>Paintings: the first hit knocks them askew, the next one drops them.</summary>
        static readonly string[] PaintingTokens =
        {
            "picture1_static", "picture2_static", "picture3_static",
            "inferno_paintings", "inferno_painting",
            "picture1", "picture2", "picture3",
        };

        /// <summary>Curtains: shot, they tear off their rod and fall.</summary>
        static readonly string[] CurtainTokens =
        {
            "inferno_curtain", "survival_curtain",
        };

        /// <summary>Fence gates: they hang too, and come off like a door.</summary>
        static readonly string[] GateTokens =
        {
            "chainlink_fence_gate", "fence_gate", "chainlink_fence",
        };

        /// <summary>Mannequins: shot enough, they topple over.</summary>
        static readonly string[] MannequinTokens =
        {
            "mp_nuked_manne", "mannequin", "manneq_",
        };

        /// <summary>Book stacks: shot, the books scatter.</summary>
        static readonly string[] BookTokens =
        {
            "books01", "books02", "books03", "books07", "books08", "books09", "books10",
            "interiors_books", "campus_books",
        };

        /// <summary>Gutters: shot, they let go of the wall and drop.</summary>
        static readonly string[] GutterTokens = { "survival_gutter" };

        /// <summary>Hedges: shot, they burst into leaves.</summary>
        static readonly string[] HedgeTokens =
        {
            "urban_hedge", "foliage_hedge", "hedge_boxy", "hedges_alpha",
        };

        /// <summary>Vines: shot, they let go and drop.</summary>
        static readonly string[] VineTokens = { "urban_vine" };

        /// <summary>Antennas: shot, they topple.</summary>
        static readonly string[] AntennaTokens = { "antenna" };

        /// <summary>Light poles: shot, they spark and topple.</summary>
        static readonly string[] PoleTokens = { "light_pole", "lampost" };

        /// <summary>Transformers: shot, they short out with sparks and fall.</summary>
        static readonly string[] TransformerTokens = { "substation_transformer", "current_transformer" };

        /// <summary>Door handles: shot, they pop off.</summary>
        static readonly string[] HandleTokens = { "door_handle" };

        /// <summary>The roof vent: shot, it spins off.</summary>
        static readonly string[] VentTokens = { "roofvent", "roof_vent" };

        /// <summary>Swingset seats: shot, they swing on their chains (they stay hanging).</summary>
        static readonly string[] SwingTokens = { "swingset" };

        /// <summary>Household things that topple: the fridge, the sofa, the shelves, the tables,
        /// the trashcans, the telephone poles.</summary>
        static readonly string[] ToppleTokens =
        {
            "refrigerator", "sofa", "book_shelf", "booth_table", "table01", "trashcan",
            "telephone_pole", "garbage_beancan", "garbage_beercan",
        };

        /// <summary>Small things that scatter: the chickens, the wine crates, the pottery.</summary>
        static readonly string[] ScatterTokens =
        {
            "chicken", "wine_crate", "aztec_pottery", "flower_pot",
        };

        /// <summary>Things that let go and drop: the clothesline.</summary>
        static readonly string[] DropTokens = { "clothesline" };

        /// <summary>Electrical things that spark and fall: the electric box, the sconces, the
        /// light fixtures, the street lights.</summary>
        static readonly string[] SparkTokens =
        {
            "electric_box", "sconce", "lightfixture", "light_hanging", "streetlight",
        };

        /// <summary>Foliage that bursts into leaves: the ferns.</summary>
        static readonly string[] FernTokens = { "hr_fern", "fern" };

        /// <summary>What kind of come-down a prop gets, by its key; null when it is not one.</summary>
        static string ComeDownKind(string key)
        {
            if (ContainsAny(key, DoorTokens)) return "door";
            if (ContainsAny(key, PaintingTokens)) return "painting";
            if (ContainsAny(key, CurtainTokens)) return "curtain";
            if (ContainsAny(key, GateTokens)) return "gate";
            if (ContainsAny(key, MannequinTokens)) return "mannequin";
            if (ContainsAny(key, BookTokens)) return "books";
            if (ContainsAny(key, GutterTokens)) return "gutter";
            if (ContainsAny(key, HedgeTokens)) return "hedge";
            if (ContainsAny(key, VineTokens)) return "vine";
            if (ContainsAny(key, AntennaTokens)) return "antenna";
            if (ContainsAny(key, PoleTokens)) return "pole";
            if (ContainsAny(key, TransformerTokens)) return "transformer";
            if (ContainsAny(key, HandleTokens)) return "handle";
            if (ContainsAny(key, VentTokens)) return "vent";
            if (ContainsAny(key, SwingTokens)) return "swing";
            if (ContainsAny(key, SparkTokens)) return "spark";
            if (ContainsAny(key, ScatterTokens)) return "scatter";
            if (ContainsAny(key, DropTokens)) return "drop";
            if (ContainsAny(key, FernTokens)) return "fern";
            if (ContainsAny(key, ToppleTokens)) return "topple";
            return null;
        }

        /// <summary>True for the kinds that hang and fall (the HingedProps switch).</summary>
        static bool IsHanging(string kind)
        {
            return kind == "door" || kind == "painting" || kind == "curtain" || kind == "gate";
        }

        /// <summary>The nearest ancestor that already carries T (not the object itself), so a
        /// part of a prop that comes down can forward its hits to the root.</summary>
        static T FindUp<T>(Transform t) where T : Component
        {
            var p = t.parent;
            while (p != null)
            {
                var c = p.GetComponent<T>();
                if (c != null) return c;
                p = p.parent;
            }
            return null;
        }

        /// <summary>Makes one loose prop a physics object: a dynamic body with a collider it can
        /// move with, and - when GrabbableProps is on - the game's own grab setup (Interactable +
        /// Throwable + a hover collider on the interaction layer, the same the lattices use).
        /// False when the object cannot take it.</summary>
        bool MakePhysical(GameObject go)
        {
            try
            {
                var mf = go.GetComponent<MeshFilter>();
                Bounds mb = mf != null && mf.sharedMesh != null
                    ? mf.sharedMesh.bounds
                    : new Bounds(Vector3.zero, Vector3.one);

                // a collider a moving body can use: the mesh collider becomes convex (Unity needs
                // that on a dynamic body), or a box stands in where there is none
                var col = go.GetComponent<Collider>();
                if (col is MeshCollider mc)
                {
                    mc.convex = true;
                }
                else if (col == null)
                {
                    var box = go.AddComponent<BoxCollider>();
                    box.center = mb.center;
                    box.size = mb.size;
                }

                // the body: mass from the size, so a book is light and a chair is not
                var rb = go.AddComponent<Rigidbody>();
                Vector3 world = Vector3.Scale(mb.size, go.transform.lossyScale);
                float volume = Mathf.Abs(world.x * world.y * world.z);
                rb.mass = Mathf.Clamp(volume * 25f, 0.5f, 8f);
                rb.linearDamping = 0.05f;
                rb.angularDamping = 0.05f;
                rb.interpolation = RigidbodyInterpolation.Interpolate;

                if (GrabbableProps.Value)
                    AddGrabSetup(go, mb);

                // and it breaks when shot or hit enough: the object goes away with a little burst of
                // dust. The bigger the prop, the more it takes: its health is multiplied by its size
                if (BreakableProps.Value)
                {
                    var b = go.AddComponent<NuketownBreakable>();
                    b.Health = PropHealth.Value * Mathf.Clamp(volume * 10f, 1f, 3f);
                    b.DamagePerHit = DamagePerHit.Value;
                    b.OnBreak += () => BreakProp(go);
                }
                return true;
            }
            catch (Exception e)
            {
                Mod.Log.Warning("Nuketown props: " + go.name + " could not become physical: " + e.Message);
                return false;
            }
        }

        /// <summary>The game's own grab setup on a physics prop: Interactable + Throwable + a
        /// hover collider on the interaction layer, the same the lattices use. The hover volume
        /// is a padded box, so a hand hovering near the prop can take it.</summary>
        internal static void AddGrabSetup(GameObject go, Bounds mb)
        {
            if (go.GetComponent<Interactable>() == null)
            {
                var inter = go.AddComponent<Interactable>();
                inter.grabAllowed = true;
            }
            if (go.GetComponent<Throwable>() == null)
            {
                var throwable = go.AddComponent<Throwable>();
                throwable.responsiveness = 1f;
                throwable.throwVelocityMultiplier = 1f;
                throwable.autoDropDistance = 1.5f;
                throwable.canBeMelee = false;
                throwable.distantGrabbable = false;
            }
            if (go.transform.Find("grab collider") != null) return;

            // the hover volume on the interaction layer, as the lattices use: the hand's
            // hover sphere only looks at that layer, and it never blocks the hand
            float scale = Mathf.Max(0.0001f, go.transform.lossyScale.magnitude / 1.732f);
            var hover = new GameObject("grab collider");
            hover.layer = InteractionTriggerLayer;
            hover.transform.SetParent(go.transform, false);
            var hb = hover.AddComponent<BoxCollider>();
            hb.center = mb.center;
            hb.size = mb.size + Vector3.one * (0.12f / scale);
            hb.isTrigger = true;
        }

        /// <summary>Attaches the come-down behaviour to one prop, by the kind ComeDownKind read
        /// from its key: a door, a painting, a curtain or a gate hangs and falls; anything else
        /// is knocked about in the style its kind asks for. False when the prop is a part of one
        /// that already carries a come-down (its hits are forwarded to the root instead).</summary>
        bool AttachComeDown(Transform t, string kind, string key)
        {
            var go = t.gameObject;

            // a mannequin's head pops off its neck when shot; the rest of the figure (a body,
            // arms) is assembled under one root object (mp_nuked_female_01, Manaqiuen, Male01,
            // ...) and the whole root comes down, so its parts move together instead of one
            // part floating away
            bool isHead = kind == "mannequin" && key.Contains("head");
            Transform fallT = t;
            if (kind == "mannequin" && !isHead)
            {
                var p = t.parent;
                if (p != null && p.parent != null &&
                    !p.name.StartsWith("prop_", StringComparison.OrdinalIgnoreCase))
                    fallT = p;
            }

            var rootH = FindUp<NuketownHinged>(fallT);
            var rootK = FindUp<NuketownKnockable>(fallT);
            if (fallT != t)
            {
                var ownH = fallT.GetComponent<NuketownHinged>();
                if (ownH != null) rootH = ownH;
                var ownK = fallT.GetComponent<NuketownKnockable>();
                if (ownK != null) rootK = ownK;
            }
            if (rootH != null || rootK != null)
            {
                // a part of a prop that already comes down: it moves with its root, and its own
                // hits count against the root's health
                if (rootH != null)
                {
                    var part = go.AddComponent<NuketownHinged>();
                    part.Root = rootH;
                }
                else
                {
                    var part = go.AddComponent<NuketownKnockable>();
                    part.Root = rootK;
                }
                return false;
            }

            if (IsHanging(kind))
            {
                var h = go.AddComponent<NuketownHinged>();
                h.Kind = kind;
                h.DamagePerHit = DamagePerHit.Value;
                h.Hinge = kind == "door" || kind == "gate";
                h.Tilt = kind == "painting";
                switch (kind)
                {
                    case "door":
                        h.Health = Mathf.Max(100f, PropHealth.Value * 4f);
                        h.Sound = WoodDebrisSound;
                        h.Push = 1.1f;
                        break;
                    case "gate":
                        h.Health = Mathf.Max(100f, PropHealth.Value * 4f);
                        h.Sound = MetalDebrisSound;
                        h.Push = 1.1f;
                        break;
                    case "painting":
                        h.Health = Mathf.Max(50f, PropHealth.Value * 0.67f);
                        h.Sound = WoodDebrisSound;
                        h.Push = 0.8f;
                        break;
                    case "curtain":
                        h.Health = Mathf.Max(25f, PropHealth.Value * 0.34f);
                        h.Push = 0.4f;
                        break;
                }
                return true;
            }

            var k = fallT.gameObject.AddComponent<NuketownKnockable>();
            k.DamagePerHit = DamagePerHit.Value;
            switch (kind)
            {
                case "mannequin":
                    if (isHead)
                    {
                        // the head: shot enough it pops off the neck and rolls
                        k.Kind = KnockStyle.Pop;
                        k.Health = Mathf.Max(50f, PropHealth.Value * 0.67f);
                        k.Sound = ConcreteDebrisSound;
                        k.Push = 1.5f;
                    }
                    else
                    {
                        k.Kind = KnockStyle.Topple;
                        k.Health = Mathf.Max(100f, PropHealth.Value * 1.34f);
                        k.Sound = ConcreteDebrisSound;
                        k.Push = 1.4f;
                    }
                    break;
                case "books":
                    k.Kind = KnockStyle.Scatter;
                    k.Health = Mathf.Max(25f, PropHealth.Value * 0.34f);
                    k.Sound = WoodDebrisSound;
                    k.Push = 1.6f;
                    break;
                case "gutter":
                    k.Kind = KnockStyle.Drop;
                    k.Health = Mathf.Max(50f, PropHealth.Value * 0.67f);
                    k.Sound = MetalDebrisSound;
                    k.Push = 0.4f;
                    break;
                case "hedge":
                    k.Kind = KnockStyle.Burst;
                    k.Health = Mathf.Max(25f, PropHealth.Value * 0.34f);
                    break;
                case "vine":
                    k.Kind = KnockStyle.Drop;
                    k.Health = Mathf.Max(25f, PropHealth.Value * 0.34f);
                    k.Push = 0.3f;
                    break;
                case "antenna":
                    k.Kind = KnockStyle.Topple;
                    k.Health = Mathf.Max(50f, PropHealth.Value);
                    k.Sound = MetalDebrisSound;
                    k.Push = 1.5f;
                    break;
                case "pole":
                case "transformer":
                    k.Kind = KnockStyle.Sparks;
                    k.Health = Mathf.Max(100f, PropHealth.Value * 1.34f);
                    k.Sound = MetalDebrisSound;
                    k.Push = 1.2f;
                    break;
                case "handle":
                    k.Kind = KnockStyle.Scatter;
                    k.Health = Mathf.Max(25f, PropHealth.Value * 0.34f);
                    k.Sound = MetalDebrisSound;
                    k.Push = 1.4f;
                    break;
                case "vent":
                    k.Kind = KnockStyle.Scatter;
                    k.Health = Mathf.Max(50f, PropHealth.Value);
                    k.Sound = MetalDebrisSound;
                    k.Push = 1.4f;
                    break;
                case "swing":
                    k.Kind = KnockStyle.Swing;
                    k.Health = Mathf.Max(50f, PropHealth.Value);
                    k.Sound = MetalDebrisSound;
                    k.Push = 1.2f;
                    k.SwingUp = 1.5f;
                    break;
                case "spark":
                    k.Kind = KnockStyle.Sparks;
                    k.Health = Mathf.Max(50f, PropHealth.Value);
                    k.Sound = MetalDebrisSound;
                    k.Push = 1.2f;
                    break;
                case "scatter":
                    k.Kind = KnockStyle.Scatter;
                    k.Health = Mathf.Max(25f, PropHealth.Value * 0.34f);
                    k.Sound = WoodDebrisSound;
                    k.Push = 1.6f;
                    break;
                case "drop":
                    k.Kind = KnockStyle.Drop;
                    k.Health = Mathf.Max(25f, PropHealth.Value * 0.34f);
                    k.Push = 0.3f;
                    break;
                case "fern":
                    k.Kind = KnockStyle.Burst;
                    k.Health = Mathf.Max(25f, PropHealth.Value * 0.34f);
                    break;
                case "topple":
                    k.Kind = KnockStyle.Topple;
                    k.Health = Mathf.Max(100f, PropHealth.Value * 1.34f);
                    k.Sound = WoodDebrisSound;
                    k.Push = 1.4f;
                    break;
            }
            if (fallT != t)
            {
                // the part that was hit forwards its hits to the root
                var part = go.AddComponent<NuketownKnockable>();
                part.Root = k;
            }
            return true;
        }

        /// <summary>Groups objects whose positions are within reach of each other: one vehicle is
        /// several of them (its body, its glass and its wheels came as separate source entities).</summary>
        static List<List<Transform>> Cluster(List<Transform> items, float radius)
        {
            var groups = new List<List<Transform>>();
            var used = new bool[items.Count];
            var stack = new Stack<int>();
            float r2 = radius * radius;
            for (int i = 0; i < items.Count; i++)
            {
                if (used[i]) continue;
                used[i] = true;
                stack.Clear();
                stack.Push(i);
                var group = new List<Transform>();
                while (stack.Count > 0)
                {
                    int a = stack.Pop();
                    group.Add(items[a]);
                    for (int b = 0; b < items.Count; b++)
                    {
                        if (used[b]) continue;
                        if ((items[a].position - items[b].position).sqrMagnitude <= r2)
                        {
                            used[b] = true;
                            stack.Push(b);
                        }
                    }
                }
                groups.Add(group);
            }
            return groups;
        }

        void BreakWindow(GameObject go)
        {
            try
            {
                PlayGameSound(GlassShardSound, go.transform.position);
                Flash(go.transform.position, 3f, 0.3f);
                UnityEngine.Object.Destroy(go);
            }
            catch (Exception e)
            {
                Mod.Log.Error("Nuketown window break: " + e);
            }
        }

        /// <summary>A loose prop broke: a little burst of dust, then the object goes away.</summary>
        void BreakProp(GameObject go)
        {
            try
            {
                Vector3 pos = go.transform.position;
                float scale = 1f;
                var mr = go.GetComponent<MeshRenderer>();
                if (mr != null)
                {
                    pos = mr.bounds.center;
                    scale = Mathf.Clamp(mr.bounds.size.magnitude * 0.6f, 0.6f, 2.2f);
                }
                SpawnPropBurst(pos, scale);
                UnityEngine.Object.Destroy(go);
            }
            catch (Exception e)
            {
                Mod.Log.Error("Nuketown prop break: " + e);
            }
        }

        /// <summary>A vehicle broke down: it explodes and stays where it is, turns black and smokes.
        /// The truck and the school bus never get here.</summary>
        void BreakVehicle(Vector3 center, List<NuketownBreakable> parts)
        {
            try
            {
                Vector3 pos = center + Vector3.up * 0.8f;
                PlayGameSound(VehicleExplosionSound, pos);

                // the explosion: the game's own effect when it was found, and the mod's own burst
                // (fireball, smoke puffs and sparks) so there are always particles
                bool game = SpawnExplosionVfx(pos);
                SpawnBurst(pos);
                Flash(pos, game ? 8f : 16f, game ? 0.4f : 0.6f);
                BlastWalls(pos, 7f);

                // and the wreck stays: black, smoking
                Blacken(parts);
                AddSmoke(center, parts);
            }
            catch (Exception e)
            {
                Mod.Log.Error("Nuketown vehicle break: " + e);
            }
        }

        /// <summary>Finds the game's own explosion effect once, at level build, so its prefab is
        /// loaded long before a vehicle breaks (an effect instantiated before its prefab finished
        /// loading shows nothing).</summary>
        void FindExplosionVfx()
        {
            if (explosionVfxTried) return;
            explosionVfxTried = true;
            string[] candidates =
            {
                "extref://footlong.base/Explosion_Generic_Small",
                "extref://footlong.base/Explosion_Generic_Tiny",
                "extref://footlong.base/Explosion_Gas",
            };
            foreach (var url in candidates)
            {
                try
                {
                    var reference = ExternalReference<VisualEffectDef>.Create(url);
                    if (reference.TryGetAsset(out var def) && def != null)
                    {
                        explosionVfx = reference;
                        def.BeginLoadingPrefab();
                        Mod.Log.Info("Nuketown: the game's explosion effect " + url + " is ready.");
                        return;
                    }
                }
                catch (Exception e)
                {
                    Mod.Log.Warning("Nuketown: " + url + " -> " + e.Message);
                }
            }
            Mod.Log.Info("Nuketown: the game's explosion effect was not found; the mod's own burst is used.");
        }

        /// <summary>The game's own explosion effect at a point, when it was found.</summary>
        bool SpawnExplosionVfx(Vector3 pos)
        {
            try
            {
                if (explosionVfx.TryGetAsset(out var def) && def != null)
                {
                    def.Instantiate(pos, Quaternion.identity);
                    return true;
                }
            }
            catch (Exception e)
            {
                Mod.Log.Warning("Nuketown: the game's explosion effect failed: " + e.Message);
            }
            return false;
        }

        /// <summary>The explosion's particles: a fireball burst, a cloud of smoke puffs and a
        /// shower of sparks, all made by the mod and drawn with the game's particle shader.</summary>
        void SpawnBurst(Vector3 pos)
        {
            try
            {
                var root = new GameObject("Nuketown blast");
                root.transform.position = pos;
                root.AddComponent<NuketownBurst>();
                root.AddComponent<NuketownTimed>().Life = 6f;

                // the fireball: one burst, additive, fast and short
                var fire = new GameObject("fire");
                fire.transform.SetParent(root.transform, false);
                var fp = fire.AddComponent<ParticleSystem>();
                var fm = fp.main;
                fm.loop = false;
                fm.playOnAwake = false;
                fm.duration = 0.3f;
                fm.startLifetime = 0.7f;
                fm.startSpeed = 5f;
                fm.startSize = 1.4f;
                fm.startColor = Color.white;
                fm.maxParticles = 80;
                fm.gravityModifier = -0.15f;
                fm.simulationSpace = ParticleSystemSimulationSpace.World;
                var fe = fp.emission;
                fe.enabled = true;
                fe.rateOverTime = 0f;
                fe.SetBursts(new[] { new ParticleSystem.Burst(0f, 30) });
                var fs = fp.shape;
                fs.enabled = true;
                fs.shapeType = ParticleSystemShapeType.Sphere;
                fs.radius = 0.5f;
                var fc = fp.colorOverLifetime;
                fc.enabled = true;
                var fg = new Gradient();
                fg.SetKeys(
                    new[]
                    {
                        new GradientColorKey(new Color(1f, 0.95f, 0.7f), 0f),
                        new GradientColorKey(new Color(1f, 0.6f, 0.15f), 0.4f),
                        new GradientColorKey(new Color(0.5f, 0.12f, 0.03f), 1f),
                    },
                    new[]
                    {
                        new GradientAlphaKey(1f, 0f),
                        new GradientAlphaKey(0.9f, 0.5f),
                        new GradientAlphaKey(0f, 1f),
                    });
                fc.color = new ParticleSystem.MinMaxGradient(fg);
                var fsz = fp.sizeOverLifetime;
                fsz.enabled = true;
                fsz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.6f, 1f, 1.6f));
                var fr = fire.GetComponent<ParticleSystemRenderer>();
                if (fr != null)
                {
                    var mat = FireMaterial();
                    if (mat != null) fr.material = mat;
                    fr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    fr.receiveShadows = false;
                }
                fp.Play();

                // the smoke: a cloud of puffs that grows and drifts
                var smoke = new GameObject("smoke");
                smoke.transform.SetParent(root.transform, false);
                var sp = smoke.AddComponent<ParticleSystem>();
                var sm = sp.main;
                sm.loop = false;
                sm.playOnAwake = false;
                sm.duration = 0.4f;
                sm.startLifetime = 2.6f;
                sm.startSpeed = 1.6f;
                sm.startSize = 1.1f;
                sm.startColor = new Color(0.12f, 0.12f, 0.12f, 0.6f);
                sm.maxParticles = 60;
                sm.gravityModifier = -0.05f;
                sm.simulationSpace = ParticleSystemSimulationSpace.World;
                var se = sp.emission;
                se.enabled = true;
                se.rateOverTime = 0f;
                se.SetBursts(new[] { new ParticleSystem.Burst(0f, 14) });
                var ss = sp.shape;
                ss.enabled = true;
                ss.shapeType = ParticleSystemShapeType.Sphere;
                ss.radius = 0.6f;
                var sc = sp.colorOverLifetime;
                sc.enabled = true;
                var sg = new Gradient();
                sg.SetKeys(
                    new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                    new[]
                    {
                        new GradientAlphaKey(0f, 0f),
                        new GradientAlphaKey(0.85f, 0.15f),
                        new GradientAlphaKey(0.4f, 0.6f),
                        new GradientAlphaKey(0f, 1f),
                    });
                sc.color = new ParticleSystem.MinMaxGradient(sg);
                var ssz = sp.sizeOverLifetime;
                ssz.enabled = true;
                ssz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.5f, 1f, 2.2f));
                var sr = smoke.GetComponent<ParticleSystemRenderer>();
                if (sr != null)
                {
                    var mat = SmokeMaterial();
                    if (mat != null) sr.material = mat;
                    sr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    sr.receiveShadows = false;
                }
                sp.Play();

                // the sparks: a fast, short shower that falls
                var sparks = new GameObject("sparks");
                sparks.transform.SetParent(root.transform, false);
                var kp = sparks.AddComponent<ParticleSystem>();
                var km = kp.main;
                km.loop = false;
                km.playOnAwake = false;
                km.duration = 0.2f;
                km.startLifetime = 0.7f;
                km.startSpeed = 8f;
                km.startSize = 0.08f;
                km.startColor = new Color(1f, 0.85f, 0.45f, 1f);
                km.maxParticles = 60;
                km.gravityModifier = 1.2f;
                km.simulationSpace = ParticleSystemSimulationSpace.World;
                var ke = kp.emission;
                ke.enabled = true;
                ke.rateOverTime = 0f;
                ke.SetBursts(new[] { new ParticleSystem.Burst(0f, 24) });
                var ks = kp.shape;
                ks.enabled = true;
                ks.shapeType = ParticleSystemShapeType.Sphere;
                ks.radius = 0.3f;
                var kc = kp.colorOverLifetime;
                kc.enabled = true;
                var kg = new Gradient();
                kg.SetKeys(
                    new[] { new GradientColorKey(new Color(1f, 0.9f, 0.6f), 0f), new GradientColorKey(new Color(1f, 0.4f, 0.1f), 1f) },
                    new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
                kc.color = new ParticleSystem.MinMaxGradient(kg);
                var kr = sparks.GetComponent<ParticleSystemRenderer>();
                if (kr != null)
                {
                    kr.renderMode = ParticleSystemRenderMode.Stretch;
                    kr.velocityScale = 0.12f;
                    kr.lengthScale = 2f;
                    var mat = FireMaterial();
                    if (mat != null) kr.material = mat;
                    kr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    kr.receiveShadows = false;
                }
                kp.Play();
            }
            catch (Exception e)
            {
                Mod.Log.Warning("Nuketown blast: " + e.Message);
            }
        }

        /// <summary>A little burst of dust when a prop is destroyed, sized to the prop.</summary>
        internal void SpawnPropBurst(Vector3 pos, float scale)
        {
            SpawnPuff(pos, scale, new Color(0.62f, 0.58f, 0.5f, 0.7f), 16);
        }

        /// <summary>A burst of leaves when a hedge is shot away.</summary>
        internal void SpawnLeafBurst(Vector3 pos, float scale)
        {
            SpawnPuff(pos, scale, new Color(0.28f, 0.45f, 0.2f, 0.85f), 30);
        }

        /// <summary>A puff of particles in a colour, sized to the prop (dust, leaves).</summary>
        void SpawnPuff(Vector3 pos, float scale, Color tint, int count)
        {
            try
            {
                var go = new GameObject("Nuketown prop burst");
                go.transform.position = pos;
                go.AddComponent<NuketownPropBurst>();
                go.AddComponent<NuketownTimed>().Life = 3f;

                var ps = go.AddComponent<ParticleSystem>();
                var main = ps.main;
                main.loop = false;
                main.playOnAwake = false;
                main.duration = 0.15f;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 1.1f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(1.2f * scale, 2.6f * scale);
                main.startSize = new ParticleSystem.MinMaxCurve(0.12f * scale, 0.3f * scale);
                main.startColor = tint;
                main.maxParticles = 40;
                main.gravityModifier = 0.25f;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                var emission = ps.emission;
                emission.enabled = true;
                emission.rateOverTime = 0f;
                emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });
                var shape = ps.shape;
                shape.enabled = true;
                shape.shapeType = ParticleSystemShapeType.Sphere;
                shape.radius = 0.15f * scale;
                var color = ps.colorOverLifetime;
                color.enabled = true;
                var gradient = new Gradient();
                gradient.SetKeys(
                    new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                    new[]
                    {
                        new GradientAlphaKey(0f, 0f),
                        new GradientAlphaKey(0.9f, 0.1f),
                        new GradientAlphaKey(0.5f, 0.5f),
                        new GradientAlphaKey(0f, 1f),
                    });
                color.color = new ParticleSystem.MinMaxGradient(gradient);
                var size = ps.sizeOverLifetime;
                size.enabled = true;
                size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.6f, 1f, 1.5f));
                var renderer = go.GetComponent<ParticleSystemRenderer>();
                if (renderer != null)
                {
                    var mat = SmokeMaterial();
                    if (mat != null) renderer.material = mat;
                    renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    renderer.receiveShadows = false;
                }
                ps.Play();
            }
            catch (Exception e)
            {
                Mod.Log.Warning("Nuketown prop burst: " + e.Message);
            }
        }

        /// <summary>A short shower of sparks, for an electrical prop shorting out (a transformer,
        /// a light pole): fast, bright, and it falls.</summary>
        internal void Sparks(Vector3 pos, float scale)
        {
            try
            {
                var go = new GameObject("Nuketown sparks");
                go.transform.position = pos;
                go.AddComponent<NuketownTimed>().Life = 3f;

                var kp = go.AddComponent<ParticleSystem>();
                var km = kp.main;
                km.loop = false;
                km.playOnAwake = false;
                km.duration = 0.2f;
                km.startLifetime = 0.7f;
                km.startSpeed = 8f * Mathf.Clamp(scale * 0.8f, 0.6f, 1.6f);
                km.startSize = 0.08f;
                km.startColor = new Color(1f, 0.85f, 0.45f, 1f);
                km.maxParticles = 60;
                km.gravityModifier = 1.2f;
                km.simulationSpace = ParticleSystemSimulationSpace.World;
                var ke = kp.emission;
                ke.enabled = true;
                ke.rateOverTime = 0f;
                ke.SetBursts(new[] { new ParticleSystem.Burst(0f, 30) });
                var ks = kp.shape;
                ks.enabled = true;
                ks.shapeType = ParticleSystemShapeType.Sphere;
                ks.radius = 0.3f;
                var kc = kp.colorOverLifetime;
                kc.enabled = true;
                var kg = new Gradient();
                kg.SetKeys(
                    new[] { new GradientColorKey(new Color(1f, 0.9f, 0.6f), 0f), new GradientColorKey(new Color(1f, 0.4f, 0.1f), 1f) },
                    new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
                kc.color = new ParticleSystem.MinMaxGradient(kg);
                var kr = go.GetComponent<ParticleSystemRenderer>();
                if (kr != null)
                {
                    kr.renderMode = ParticleSystemRenderMode.Stretch;
                    kr.velocityScale = 0.12f;
                    kr.lengthScale = 2f;
                    var mat = FireMaterial();
                    if (mat != null) kr.material = mat;
                    kr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    kr.receiveShadows = false;
                }
                kp.Play();
            }
            catch (Exception e)
            {
                Mod.Log.Warning("Nuketown sparks: " + e.Message);
            }
        }

        /// <summary>The combined world bounds of a prop's renderers: a prop can be several parts
        /// (a mannequin's body, head and arms; a door's leaf and end piece; a whole mannequin
        /// under a root object that has no renderer of its own).</summary>
        internal static Bounds BoundsOf(GameObject go)
        {
            Bounds b = new Bounds(go.transform.position, Vector3.zero);
            bool any = false;
            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                if (r == null) continue;
                if (!any)
                {
                    b = r.bounds;
                    any = true;
                }
                else b.Encapsulate(r.bounds);
            }
            if (!any) b = new Bounds(go.transform.position, Vector3.one);
            return b;
        }

        /// <summary>Turns a prop into a physics object and pushes it: what happens when a door
        /// comes off its hinges, a painting drops, or a knocked prop topples, drops or scatters.
        /// Every collider of the prop (its own and its parts') is made convex so one body can
        /// carry them all, the watchers stop, and the prop can be grabbed afterwards.</summary>
        internal static void MakeFall(GameObject go, Vector3 point, Vector3 normal, float push, float down,
                                      string sound, float burstScale)
        {
            try
            {
                foreach (var c in go.GetComponentsInChildren<Collider>())
                    if (c is MeshCollider mc) mc.convex = true;
                foreach (var w in go.GetComponentsInChildren<NuketownWatcher>()) w.enabled = false;

                var rb = go.GetComponent<Rigidbody>();
                if (rb == null) rb = go.AddComponent<Rigidbody>();
                Bounds b = BoundsOf(go);
                float volume = Mathf.Abs(b.size.x * b.size.y * b.size.z);
                rb.mass = Mathf.Clamp(volume * 30f, 1f, 40f);
                rb.linearDamping = 0.08f;
                rb.angularDamping = 0.12f;
                rb.interpolation = RigidbodyInterpolation.Interpolate;
                rb.collisionDetectionMode = CollisionDetectionMode.Continuous;

                // the push comes from where it was hit: away from the surface (a door off its
                // hinges, a painting off the wall) and a little down, so it falls
                Vector3 dir = normal.sqrMagnitude > 0.01f ? normal.normalized : -go.transform.forward;
                Vector3 impulse = (dir * push + Vector3.down * down) * rb.mass * 1.4f;
                rb.AddForceAtPosition(impulse, point, ForceMode.Impulse);

                if (!string.IsNullOrEmpty(sound)) PlayGameSound(sound, point);
                if (burstScale > 0f) I.SpawnPropBurst(point, burstScale);

                if (GrabbableProps.Value)
                {
                    var mf = go.GetComponent<MeshFilter>();
                    Bounds mb = mf != null && mf.sharedMesh != null
                        ? mf.sharedMesh.bounds
                        : new Bounds(Vector3.zero, Vector3.one);
                    AddGrabSetup(go, mb);
                }
                if (go.GetComponent<NuketownFall>() == null) go.AddComponent<NuketownFall>();
            }
            catch (Exception e)
            {
                Mod.Log.Error("Nuketown fall: " + e);
            }
        }

        /// <summary>Paints every part of the wreck black: one material made from the vehicle's own
        /// (so it keeps the game's shader) with the colour turned down, and the wreck marker the
        /// self-test looks for.</summary>
        static void Blacken(List<NuketownBreakable> parts)
        {
            Material black = null;
            foreach (var b in parts)
            {
                if (b == null || b.gameObject == null) continue;
                if (b.gameObject.GetComponent<NuketownWreck>() == null)
                    b.gameObject.AddComponent<NuketownWreck>();
                foreach (var mr in b.gameObject.GetComponentsInChildren<MeshRenderer>())
                {
                    if (mr == null) continue;
                    if (black == null)
                    {
                        var first = mr.sharedMaterial;
                        if (first == null) continue;
                        black = new Material(first) { name = "Nuketown wreck" };
                        if (black.HasProperty("_BaseColor")) black.SetColor("_BaseColor", Color.black);
                        if (black.HasProperty("_Color")) black.SetColor("_Color", Color.black);
                        if (black.HasProperty("_Tint")) black.SetColor("_Tint", Color.black);
                        if (black.HasProperty("_Smoothness")) black.SetFloat("_Smoothness", 0.1f);
                        if (black.HasProperty("_Glossiness")) black.SetFloat("_Glossiness", 0.1f);
                        if (black.HasProperty("_Metallic")) black.SetFloat("_Metallic", 0f);
                    }
                    var mats = mr.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++)
                        mats[i] = black;
                    mr.sharedMaterials = mats;
                }
            }
        }

        /// <summary>Adds the wreck's smoke: a Unity particle system the game draws with its own
        /// particle shader, from the top of the wreck, rising slowly.</summary>
        void AddSmoke(Vector3 center, List<NuketownBreakable> parts)
        {
            try
            {
                // from the top of the wreck, not its middle
                Bounds bounds = new Bounds(center, Vector3.zero);
                bool any = false;
                foreach (var b in parts)
                {
                    if (b == null || b.gameObject == null) continue;
                    foreach (var r in b.gameObject.GetComponentsInChildren<Renderer>())
                    {
                        if (r == null) continue;
                        if (!any)
                        {
                            bounds = r.bounds;
                            any = true;
                        }
                        else
                        {
                            bounds.Encapsulate(r.bounds);
                        }
                    }
                }
                Vector3 at = any
                    ? new Vector3(bounds.center.x, bounds.max.y - bounds.extents.y * 0.25f, bounds.center.z)
                    : center + Vector3.up;

                var go = new GameObject("Nuketown smoke");
                go.transform.position = at;
                go.AddComponent<NuketownSmoke>();

                var ps = go.AddComponent<ParticleSystem>();
                var main = ps.main;
                main.loop = true;
                main.playOnAwake = false;
                main.startLifetime = 4f;
                main.startSpeed = 0.6f;
                main.startSize = 0.9f;
                main.startColor = new Color(0.10f, 0.10f, 0.10f, 0.5f);
                main.maxParticles = 160;
                main.gravityModifier = -0.06f;
                main.simulationSpace = ParticleSystemSimulationSpace.World;

                var emission = ps.emission;
                emission.enabled = true;
                emission.rateOverTime = 16f;

                var shape = ps.shape;
                shape.enabled = true;
                shape.shapeType = ParticleSystemShapeType.Sphere;
                shape.radius = 0.7f;

                var color = ps.colorOverLifetime;
                color.enabled = true;
                var gradient = new Gradient();
                gradient.SetKeys(
                    new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                    new[]
                    {
                        new GradientAlphaKey(0f, 0f),
                        new GradientAlphaKey(0.9f, 0.12f),
                        new GradientAlphaKey(0.6f, 0.55f),
                        new GradientAlphaKey(0f, 1f),
                    });
                color.color = new ParticleSystem.MinMaxGradient(gradient);

                var size = ps.sizeOverLifetime;
                size.enabled = true;
                size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.5f, 1f, 1.9f));

                var noise = ps.noise;
                noise.enabled = true;
                noise.strength = 0.5f;
                noise.frequency = 0.25f;

                var renderer = go.GetComponent<ParticleSystemRenderer>();
                if (renderer != null)
                {
                    renderer.renderMode = ParticleSystemRenderMode.Billboard;
                    var smoke = SmokeMaterial();
                    if (smoke != null) renderer.material = smoke;
                    renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    renderer.receiveShadows = false;
                }
                ps.Play();
            }
            catch (Exception e)
            {
                Mod.Log.Warning("Nuketown smoke: " + e.Message);
            }
        }

        /// <summary>The game's own particle shader (the one its levels' particle systems draw with).</summary>
        const string SmokeShaderName = "Universal Render Pipeline/Particles/Unlit";

        /// <summary>The smoke material, made once: the game's particle shader, a soft round puff the
        /// mod makes itself, blending alpha.</summary>
        static Material SmokeMaterial()
        {
            if (smokeMaterial != null) return smokeMaterial;
            try
            {
                Shader shader = Mod.Bundles.GameShader(SmokeShaderName);
                if (shader == null)
                {
                    smokeShaderHold = Mod.Bundles.HoldGameShader(SmokeShaderName);
                    shader = smokeShaderHold != null ? smokeShaderHold.Shader : null;
                }
                if (shader == null) shader = Shader.Find(SmokeShaderName);
                if (shader == null) shader = Shader.Find("Sprites/Default");
                if (shader == null)
                {
                    Mod.Log.Warning("Nuketown smoke: no particle shader was found; the wrecks smoke invisibly.");
                    return null;
                }
                var material = new Material(shader) { name = "Nuketown smoke" };
                var puff = SoftPuff();
                if (material.HasProperty("_BaseMap")) material.SetTexture("_BaseMap", puff);
                if (material.HasProperty("_MainTex")) material.SetTexture("_MainTex", puff);
                if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", Color.white);
                if (material.HasProperty("_Color")) material.SetColor("_Color", Color.white);
                // alpha blending, no depth write: the game's own smoke look
                if (material.HasProperty("_Surface")) material.SetFloat("_Surface", 1f);
                if (material.HasProperty("_Blend")) material.SetFloat("_Blend", 0f);
                if (material.HasProperty("_SrcBlend")) material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                if (material.HasProperty("_DstBlend")) material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                if (material.HasProperty("_ZWrite")) material.SetFloat("_ZWrite", 0f);
                material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                material.DisableKeyword("_ALPHATEST_ON");
                material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
                material.SetOverrideTag("RenderType", "Transparent");
                smokeMaterial = material;
                return smokeMaterial;
            }
            catch (Exception e)
            {
                Mod.Log.Warning("Nuketown smoke: the smoke material failed: " + e.Message);
                return null;
            }
        }

        /// <summary>The fire material, made once: the same soft puff, drawn additively.</summary>
        static Material FireMaterial()
        {
            if (fireMaterial != null) return fireMaterial;
            var baseMat = SmokeMaterial();
            if (baseMat == null) return null;
            try
            {
                fireMaterial = new Material(baseMat) { name = "Nuketown fire" };
                if (fireMaterial.HasProperty("_Blend")) fireMaterial.SetFloat("_Blend", 2f);
                if (fireMaterial.HasProperty("_SrcBlend")) fireMaterial.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                if (fireMaterial.HasProperty("_DstBlend")) fireMaterial.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
                if (fireMaterial.HasProperty("_ZWrite")) fireMaterial.SetFloat("_ZWrite", 0f);
                fireMaterial.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                fireMaterial.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
                fireMaterial.SetOverrideTag("RenderType", "Transparent");
                return fireMaterial;
            }
            catch (Exception e)
            {
                Mod.Log.Warning("Nuketown fire: " + e.Message);
                return null;
            }
        }

        /// <summary>A soft round puff for the smoke, made once: white, fading to nothing at the rim.</summary>
        static Texture2D SoftPuff()
        {
            if (softPuff != null) return softPuff;
            const int n = 64;
            var texture = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = "Nuketown puff" };
            var pixels = new Color32[n * n];
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n * 2f - 1f;
                    float dy = (y + 0.5f) / n * 2f - 1f;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(1f - d);
                    a *= a;
                    pixels[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            }
            texture.SetPixels32(pixels);
            texture.Apply();
            texture.wrapMode = TextureWrapMode.Clamp;
            softPuff = texture;
            return softPuff;
        }

        /// <summary>Plays one of the game's own sounds at a point, through the game's sound system
        /// (its mixer, the sound effects volume setting). The first failure is logged once.</summary>
        internal static void PlayGameSound(string id, Vector3 pos)
        {
            try
            {
                var audio = Singleton<Audio>.I;
                if (audio == null)
                    return;
                var evt = default(FMODUnity.EventReference);
                evt.Guid = FMOD.GUID.Parse(id);
                audio.PlaySound(evt, pos);
            }
            catch (Exception e)
            {
                if (!soundWarned)
                {
                    soundWarned = true;
                    Mod.Log.Warning("Nuketown: a game sound could not play: " + e.Message);
                }
            }
        }

        internal static void Flash(Vector3 pos, float intensity, float life)
        {
            var go = new GameObject("nuketown flash");
            go.transform.position = pos;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.range = 25f;
            l.intensity = intensity;
            l.color = new Color(1f, 0.62f, 0.28f);
            var f = go.AddComponent<NuketownFlash>();
            f.Intensity = intensity;
            f.Life = life;
        }

        // ---- the fun bits (menu Nuketown > Add Fun Spawns) ----

        /// <summary>A car's first hit: the game's own alarm sound, and two amber lights blink at
        /// the car's top for a few seconds.</summary>
        void AlarmVehicle(Vector3 at)
        {
            try
            {
                PlayGameSound(CarAlarmSound, at);
                for (int side = -1; side <= 1; side += 2)
                {
                    var go = new GameObject("nuketown alarm light");
                    go.transform.position = at + new Vector3(side * 0.8f, 1.15f, 0f);
                    var l = go.AddComponent<Light>();
                    l.type = LightType.Point;
                    l.range = 14f;
                    l.intensity = 3.5f;
                    l.color = new Color(1f, 0.72f, 0.25f);
                    go.AddComponent<NuketownBlinker>().Life = 5f;
                }
            }
            catch (Exception e)
            {
                Mod.Log.Warning("Nuketown alarm: " + e.Message);
            }
        }

        /// <summary>Looks for the fun spawns' orange barrels for a while (the game places the
        /// level's items as it builds), and makes each one explosive: shot enough, it goes up in
        /// the game's own explosion with the mod's fireball, and takes its neighbours with it.</summary>
        IEnumerator BarrelWatch()
        {
            for (int attempt = 0; attempt < 20; attempt++)
            {
                int found = AttachBarrels();
                if (found > 0)
                {
                    CountBarrels = found;
                    Mod.Log.Info("Nuketown barrels: " + found + " barrel(s) are explosive.");
                    yield break;
                }
                yield return new WaitForSeconds(0.5f);
            }
        }

        int AttachBarrels()
        {
            int n = 0;
            var scene = SceneManager.GetActiveScene();
            foreach (var root in scene.GetRootGameObjects())
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                {
                    if (t.name.IndexOf("metalbarrel", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    var go = t.gameObject;
                    if (go.GetComponent<NuketownBreakable>() != null) continue;
                    var b = go.AddComponent<NuketownBreakable>();
                    b.Health = 100f;
                    b.DamagePerHit = DamagePerHit.Value;
                    var at = go.transform.position;
                    b.OnBreak += () => BreakBarrel(go, at);
                    n++;
                }
            return n;
        }

        void BreakBarrel(GameObject go, Vector3 at)
        {
            PlayGameSound(VehicleExplosionSound, at);
            SpawnExplosionVfx(at);
            SpawnBurst(at);
            Flash(at, 8f, 0.6f);
            BlastWalls(at, 6f);
            // the blast takes the barrels next to it with it
            foreach (var b in Resources.FindObjectsOfTypeAll<NuketownBreakable>())
            {
                if (b == null || b.Broken || b.gameObject == go) continue;
                if (!b.gameObject.scene.IsValid()) continue;
                if (Vector3.Distance(b.transform.position, at) > 6f) continue;
                b.Hurt(200f);
            }
            if (go != null) Destroy(go);
        }

        /// <summary>The TV screen's break: a shower of sparks, the glass sound, and the screen
        /// goes dark (a copy of its own material with the colours turned down).</summary>
        void BreakScreen(GameObject go)
        {
            try
            {
                var at = go.transform.position;
                PlayGameSound(GlassShardSound, at);
                SpawnPropBurst(at, 1.6f);
                var mr = go.GetComponent<MeshRenderer>();
                if (mr == null) return;
                var mats = mr.sharedMaterials;
                Material dead = null;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null || !IsScreenName(mats[i].name)) continue;
                    if (dead == null)
                    {
                        dead = new Material(mats[i]) { name = "Nuketown dead screen" };
                        if (dead.HasProperty("_Color")) dead.SetColor("_Color", new Color(0.02f, 0.02f, 0.02f));
                        if (dead.HasProperty("_BaseColor")) dead.SetColor("_BaseColor", new Color(0.02f, 0.02f, 0.02f));
                        if (dead.HasProperty("_Cubemap")) dead.SetTexture("_Cubemap", null);
                    }
                    mats[i] = dead;
                }
                mr.sharedMaterials = mats;
            }
            catch (Exception e)
            {
                Mod.Log.Warning("Nuketown screens: " + e.Message);
            }
        }

        /// <summary>The hidden red button on the TV stand: a small cube the player can shoot or
        /// punch. It starts the nuke.</summary>
        void SetupNukeButton()
        {
            try
            {
                var stand = FindRoot("TvStand");
                if (stand == null)
                {
                    Mod.Log.Warning("Nuketown nuke: the TV stand was not found; no button.");
                    return;
                }
                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = "Nuketown nuke button";
                go.layer = stand.layer;
                go.transform.SetParent(stand.transform, false);
                go.transform.position = stand.transform.position + new Vector3(0.3f, 0.95f, 0f);
                go.transform.localScale = new Vector3(0.1f, 0.06f, 0.1f);
                var mr = go.GetComponent<MeshRenderer>();
                if (mr != null)
                {
                    var mat = Mod.Items.GameMaterial("Nuketown nuke button", null, null, null,
                        new Color(0.75f, 0.06f, 0.06f));
                    if (mat != null) mr.sharedMaterial = mat;
                }
                var b = go.AddComponent<NuketownBreakable>();
                b.Health = 1f;
                b.DamagePerHit = DamagePerHit.Value;
                b.OnBreak += () => StartNuke(go.transform.position);
                Mod.Log.Info("Nuketown nuke: the button stands at the TV stand (" +
                             go.transform.position.ToString("F1") + ").");
            }
            catch (Exception e)
            {
                Mod.Log.Warning("Nuketown nuke: " + e.Message);
            }
        }

        void StartNuke(Vector3 at)
        {
            if (nukeRunning) return;
            nukeRunning = true;
            StartCoroutine(NukeCountdown(at));
        }

        IEnumerator NukeCountdown(Vector3 at)
        {
            Mod.Log.Info("Nuketown nuke: the countdown started.");
            PlayGameSound(CarAlarmSound, at);
            for (int i = 6; i > 0; i--)
            {
                PlayGameSound(CountdownBeepSound, at);
                yield return new WaitForSeconds(1f);
            }
            Vector3 center = MapCenter();
            Mod.Log.Info("Nuketown nuke: the blast at " + center.ToString("F1") + ".");
            PlayGameSound(BigBlastSound, center);
            SpawnExplosionVfx(center);
            SpawnBurst(center);
            Flash(center, 60f, 1.4f);
            BlastWalls(center, 40f);
            BlastWalls(center + UnityEngine.Random.insideUnitSphere * 8f, 40f);
            BlastWalls(center - UnityEngine.Random.insideUnitSphere * 8f, 40f);
            yield return new WaitForSeconds(0.5f);
            Flash(center, 30f, 2f);
            int broken = 0;
            foreach (var b in Resources.FindObjectsOfTypeAll<NuketownBreakable>())
            {
                if (b == null || b.Broken) continue;
                if (!b.gameObject.scene.IsValid()) continue;
                if (Vector3.Distance(b.transform.position, center) > 40f) continue;
                b.Hurt(1e9f);
                broken++;
            }
            Mod.Log.Info("Nuketown nuke: " + broken + " thing(s) went with it.");
            yield return new WaitForSeconds(1.5f);
            nukeRunning = false;
        }

        /// <summary>The middle of the map, from the bounds of everything the level draws.</summary>
        static Vector3 MapCenter()
        {
            var root = FindRoot("Nuketown Map");
            if (root == null) root = FindRoot("Nuketown Props");
            if (root == null) return Vector3.zero;
            var rs = root.GetComponentsInChildren<Renderer>(false);
            if (rs.Length == 0) return root.transform.position;
            var b = rs[0].bounds;
            for (int i = 1; i < rs.Length; i++)
                if (rs[i] != null) b.Encapsulate(rs[i].bounds);
            return b.center;
        }

        // ---- the map reacts to bullets, and the map's bounds are soft ----

        /// <summary>The game's thin drywall surface, for a wall's breach. Found once.</summary>
        static SurfaceMaterialDef thinSurface;
        static bool thinSurfaceTried;
        internal static SurfaceMaterialDef ThinSurface()
        {
            if (thinSurface != null || thinSurfaceTried) return thinSurface;
            thinSurfaceTried = true;
            thinSurface = FindSurface("Drywall_6_35");
            if (thinSurface == null)
                Mod.Log.Warning("Nuketown walls: the game's thin surface was not found; walls stay solid.");
            return thinSurface;
        }

        /// <summary>The game's "air" surface, for the invisible walls: bullets fly through.</summary>
        static SurfaceMaterialDef airSurface;
        static bool airSurfaceTried;
        internal static SurfaceMaterialDef AirSurface()
        {
            if (airSurface != null || airSurfaceTried) return airSurface;
            airSurfaceTried = true;
            airSurface = FindSurface("Air");
            if (airSurface == null)
                Mod.Log.Warning("Nuketown bounds: the game's air surface was not found; bullets still stop at the walls.");
            return airSurface;
        }

        static SurfaceMaterialDef FindSurface(string name)
        {
            try
            {
                foreach (var def in ContentLoadManager.GetAssetsOfType<SurfaceMaterialDef>())
                {
                    if (def == null) continue;
                    if (def.name != null && def.name.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0)
                        return def;
                }
            }
            catch (Exception e)
            {
                Mod.Log.Warning("Nuketown surfaces: " + e.Message);
            }
            return null;
        }

        /// <summary>The invisible walls the map's author added: bullets fly through them (the
        /// game's "air" surface) and thrown things pass (the walls ignore every rigidbody that is
        /// not an enemy), while the player and the enemies are still kept in.</summary>
        IEnumerator SoftBoundsWatch()
        {
            var root = FindRoot("InvisableWalls");
            if (root == null) root = FindRoot("InvisibleWalls");
            if (root == null)
            {
                Mod.Log.Info("Nuketown bounds: no invisible walls were found.");
                yield break;
            }
            var walls = new List<Collider>();
            foreach (var c in root.GetComponentsInChildren<Collider>(true))
                if (c != null) walls.Add(c);
            CountSoftWalls = walls.Count;
            if (walls.Count == 0) yield break;

            var air = AirSurface();
            int dressed = 0;
            if (air != null)
                foreach (var c in walls)
                {
                    var sm = c.GetComponent<SurfaceMaterial>();
                    if (sm == null || sm.Def == air) continue;
                    sm.Def = air;
                    dressed++;
                }
            Mod.Log.Info("Nuketown bounds: " + walls.Count + " invisible wall(s), " + dressed +
                         " dressed as air (bullets fly through).");

            var seen = new HashSet<int>();
            var wait = new WaitForSeconds(1.5f);
            while (root != null)
            {
                int n = 0;
                foreach (var rb in FindObjectsByType<Rigidbody>(FindObjectsSortMode.None))
                {
                    if (rb == null) continue;
                    if (!seen.Add(rb.GetInstanceID())) continue;
                    if (rb.GetComponentInParent<Sosig>() != null) continue;
                    foreach (var c in rb.GetComponentsInChildren<Collider>())
                    {
                        if (c == null) continue;
                        foreach (var w in walls)
                            if (w != null) Physics.IgnoreCollision(c, w);
                    }
                    if (++n % 40 == 0) yield return null;
                }
                yield return wait;
            }
        }

        // ---- the wall pieces, for the cut that goes through a wall ----

        /// <summary>Every wall piece of the level, so a hole punched in one can cut the pieces
        /// right behind the hit and nowhere else.</summary>
        static readonly List<NuketownWall> wallPieces = new List<NuketownWall>();

        internal static void RegisterWall(NuketownWall wall)
        {
            if (wall != null && !wallPieces.Contains(wall)) wallPieces.Add(wall);
        }

        internal static void UnregisterWall(NuketownWall wall)
        {
            wallPieces.Remove(wall);
        }

        /// <summary>Extends a cut made in one piece to the pieces around the hit: the wall's
        /// other face, or the layer right behind it, so the hole really goes through. Only
        /// pieces whose bounds meet the cut's small cylinder are asked, and each piece's own
        /// material cuts exactly what lies inside the cylinder - so a wall farther away, or one
        /// the bullet never reached, is never touched.</summary>
        internal static void CutNearbyWalls(NuketownWall hit, Vector3 point, Vector3 normal, float size, float seed, bool jagged)
        {
            if (HoleShader == null) return;
            float reach = size * 0.75f + 0.55f;      // the cut reaches 0.5 m into the wall
            float reachSq = reach * reach;
            for (int i = wallPieces.Count - 1; i >= 0; i--)
            {
                var w = wallPieces[i];
                if (w == null) { wallPieces.RemoveAt(i); continue; }
                if (w == hit) continue;
                var rend = w.Rend;
                if (rend == null) continue;
                if (rend.bounds.SqrDistance(point) > reachSq) continue;
                w.NeighborCut(point, normal, size, seed, jagged);
            }
        }

        // ---- what a round does to the walls ----

        /// <summary>True when the round is hot: it carries an ignition chance (incendiary).</summary>
        internal static bool Hot(in HitSummary hit)
        {
            return hit.DamageSettings.IgnitionChance > 0f;
        }

        /// <summary>How big a hole a round makes, in meters across, and whether it is torn
        /// (jagged): a rifle or pistol round punches a hole the size of the round itself, a
        /// little wider and wider still when it expands - a clean circle. A shotgun (buckshot
        /// or a slug) tears a big jagged one. The mass is the fallback when the shape cannot be
        /// read.</summary>
        internal static float HoleSize(in HitSummary hit, out bool jagged)
        {
            jagged = false;
            float mm = 0f;
            float expand = 1f;
            bool shot = false;
            try
            {
                var world = World.DefaultGameObjectInjectionWorld;
                if (world != null && world.IsCreated)
                {
                    var em = world.EntityManager;
                    var e = hit.Main.Instance;
                    if (em.Exists(e))
                    {
                        var shape = em.GetComponentData<ProjectileShape>(e);
                        mm = shape.ReferenceDiameter * 1000f;
                        if (shape.IsExpanding) expand = 1.3f;
                        if (shape.IsSpherical) shot = true;        // buckshot
                        if (mm >= 15f) shot = true;                // a 12 or 20 gauge slug
                    }
                }
            }
            catch (Exception)
            {
                // the shape could not be read: the mass says roughly how big the round is
            }
            if (mm <= 0.1f)
                mm = 45f * Mathf.Pow(Mathf.Max(0.0005f, hit.TotalMass), 1f / 3f);
            if (shot)
            {
                jagged = true;
                return Mathf.Clamp(mm * 0.007f, 0.05f, 0.15f);      // a 12 gauge: 11 cm across
            }
            return Mathf.Clamp(mm * 0.00075f * expand, 0.003f, 0.025f); // a 5.45: 4 mm, a .50: 9.5 mm
        }

        /// <summary>An explosion near the walls: shrapnel holes, burn marks and smoke on every
        /// wall piece the blast can reach.</summary>
        internal static void BlastWalls(Vector3 at, float radius)
        {
            try
            {
                for (int i = 0; i < 10; i++)
                {
                    var dir = UnityEngine.Random.onUnitSphere;
                    if (dir.y < -0.5f) dir.y = -0.5f;
                    RaycastHit hit;
                    if (!Physics.Raycast(at, dir, out hit, radius, ~0, QueryTriggerInteraction.Ignore))
                        continue;
                    var wall = hit.collider != null ? hit.collider.GetComponentInParent<NuketownWall>() : null;
                    if (wall == null) continue;
                    wall.Blast(hit.point, hit.normal);
                }
            }
            catch (Exception e)
            {
                Mod.Log.WarningOnce("blast walls", "Nuketown walls: a blast could not mark the walls: " + e.Message);
            }
        }

        /// <summary>A small burst of smoke at a point (a hot round's or a blast's mark).</summary>
        internal static void PuffSmoke(Vector3 at, float scale)
        {
            try
            {
                var go = new GameObject("nuketown puff");
                go.transform.position = at;
                var ps = go.AddComponent<ParticleSystem>();
                var main = ps.main;
                main.loop = false;
                main.playOnAwake = false;
                main.duration = 0.6f;
                main.startLifetime = 2.2f;
                main.startSpeed = 0.5f;
                main.startSize = 0.35f * scale;
                main.startColor = new Color(0.12f, 0.11f, 0.10f, 0.55f);
                main.maxParticles = 40;
                main.gravityModifier = -0.05f;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                var emission = ps.emission;
                emission.enabled = true;
                emission.rateOverTime = 0f;
                emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)Mathf.Clamp(10f * scale, 4f, 24f)) });
                var shape = ps.shape;
                shape.enabled = true;
                shape.shapeType = ParticleSystemShapeType.Sphere;
                shape.radius = 0.12f * scale;
                var color = ps.colorOverLifetime;
                color.enabled = true;
                var gradient = new Gradient();
                gradient.SetKeys(
                    new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                    new[]
                    {
                        new GradientAlphaKey(0f, 0f),
                        new GradientAlphaKey(0.8f, 0.15f),
                        new GradientAlphaKey(0f, 1f),
                    });
                color.color = new ParticleSystem.MinMaxGradient(gradient);
                var size = ps.sizeOverLifetime;
                size.enabled = true;
                size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.6f, 1f, 1.8f));
                var renderer = go.GetComponent<ParticleSystemRenderer>();
                if (renderer != null)
                {
                    renderer.renderMode = ParticleSystemRenderMode.Billboard;
                    var smoke = SmokeMaterial();
                    if (smoke != null) renderer.material = smoke;
                    renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    renderer.receiveShadows = false;
                }
                go.AddComponent<NuketownTimed>().Life = 4f;
                ps.Play();
            }
            catch (Exception e)
            {
                Mod.Log.WarningOnce("puff smoke", "Nuketown walls: a smoke puff failed: " + e.Message);
            }
        }
    }

    /// <summary>What a window or a vehicle part listens with: the game calls OnHit for bullets and
    /// BluntHit for melee, and after enough damage the OnBreak event runs.</summary>
    public class NuketownBreakable : MonoBehaviour, IGetHit, IGetBluntHit
    {
        public float Health = 1f;
        public float DamagePerHit = 50f;
        public bool Broken { get; private set; }
        public event Action OnBreak;

        /// <summary>Every hit that lands, before the health is counted down (the car alarm
        /// listens here).</summary>
        public event Action OnDamaged;

        public void OnHit(in HitSummary hit)
        {
            Hurt(DamagePerHit);
        }

        public void BluntHit(BluntHitSummary summary)
        {
            Hurt(DamagePerHit);
        }

        public void Hurt(float damage)
        {
            if (Broken || damage <= 0f) return;
            try
            {
                OnDamaged?.Invoke();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
            Health -= damage;
            if (Health > 0f) return;
            Broken = true;
            try
            {
                OnBreak?.Invoke();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
        }
    }

    /// <summary>How a knocked prop comes down.</summary>
    public enum KnockStyle
    {
        /// <summary>Falls over: the hit's push tips it (mannequins, antennas).</summary>
        Topple,
        /// <summary>Lets go and drops (gutters, vines).</summary>
        Drop,
        /// <summary>Flies apart with the hit (books, handles, the roof vent).</summary>
        Scatter,
        /// <summary>Bursts where it is (a hedge's leaves) and is gone.</summary>
        Burst,
        /// <summary>Sparks and flashes (an electrical prop), then falls over.</summary>
        Sparks,
        /// <summary>Hangs from an anchor above (a swing's seat) and swings when hit.</summary>
        Swing,
        /// <summary>Comes off its parent (a mannequin's head) and rolls.</summary>
        Pop,
    }

    /// <summary>A prop that hangs and comes down when damaged enough: a door (hits near its
    /// hinge edges count HingeBonus times), a painting (the first hit knocks it askew, the next
    /// drops it), a curtain or a gate. A part of the prop that carries one with Root set only
    /// forwards its hits to the root, so a hit anywhere on the prop counts.</summary>
    public class NuketownHinged : MonoBehaviour, IGetHit, IGetBluntHit
    {
        public float Health = 600f;
        public float DamagePerHit = 50f;

        /// <summary>Hits within this distance of a vertical edge count HingeBonus times.</summary>
        public float HingeRange = 0.12f;
        public float HingeBonus = 3f;

        /// <summary>Doors and gates: the hinge edges matter. False for paintings and curtains.</summary>
        public bool Hinge = true;

        /// <summary>Paintings: the first hit knocks it askew instead of counting down.</summary>
        public bool Tilt;

        /// <summary>What it is (door, painting, curtain, gate), for the logs and the self-test.</summary>
        public string Kind = "door";

        /// <summary>The game sound it makes when it comes down.</summary>
        public string Sound;

        /// <summary>How hard it is pushed off, for the fall impulse.</summary>
        public float Push = 1f;

        /// <summary>Set on a part of the prop: its hits go to the root instead.</summary>
        public NuketownHinged Root;

        public bool Broken { get { return Root != null ? Root.Broken : broken; } }
        public bool Tilted { get { return Root != null ? Root.Tilted : tilted; } }
        public float Damage { get { return Root != null ? Root.Damage : damage; } }
        public event Action OnFall;

        bool broken;
        bool tilted;
        float damage;

        public void OnHit(in HitSummary hit)
        {
            if (Root != null)
            {
                Root.HitFrom(hit);
                return;
            }
            HitFrom(hit);
        }

        public void BluntHit(BluntHitSummary summary)
        {
            if (Root != null)
            {
                Root.Hurt(Root.DamagePerHit, summary.position, summary.normal);
                return;
            }
            Hurt(DamagePerHit, summary.position, summary.normal);
        }

        /// <summary>One shot's worth of damage, with the hinge bonus when it landed near a hinge
        /// edge (any pellet of a shell counts).</summary>
        void HitFrom(in HitSummary hit)
        {
            float amount = DamagePerHit;
            if (Hinge)
            {
                float best = HingeDistance(hit.AveragePoint);
                var hits = hit.Hits;
                for (int i = 0; i < hits.Length; i++)
                {
                    float d = HingeDistance(hits[i].Position);
                    if (d < best) best = d;
                }
                if (best <= HingeRange) amount *= HingeBonus;
            }
            Hurt(amount, hit.AveragePoint, hit.AverageNormal);
        }

        /// <summary>How far a point is from the nearest hinge edge, in meters. The piece's
        /// thinnest axis is its thickness, the longest is its height, so the hinges sit at the
        /// two ends of the remaining (width) axis.</summary>
        public float HingeDistance(Vector3 world)
        {
            Bounds b = MeshBounds();
            int wide = WidthAxis(b);
            Vector3 local = transform.InverseTransformPoint(world);
            float a = local[wide] - b.min[wide];
            float c = b.max[wide] - local[wide];
            return Mathf.Min(a, c) * Mathf.Abs(transform.lossyScale[wide]);
        }

        /// <summary>The world point at the middle of a hinge edge (the self-test uses it).</summary>
        public Vector3 HingePoint(bool left)
        {
            Bounds b = MeshBounds();
            int wide = WidthAxis(b);
            Vector3 local = b.center;
            local[wide] = left ? b.min[wide] : b.max[wide];
            return transform.TransformPoint(local);
        }

        Bounds MeshBounds()
        {
            var mf = GetComponent<MeshFilter>();
            return mf != null && mf.sharedMesh != null
                ? mf.sharedMesh.bounds
                : new Bounds(Vector3.zero, Vector3.one);
        }

        /// <summary>The axis across the piece's width: the thinnest axis is its thickness, the
        /// longest is its height, and the width is the one left.</summary>
        static int WidthAxis(Bounds b)
        {
            Vector3 e = b.size;
            int thin = e.x <= e.y && e.x <= e.z ? 0 : (e.y <= e.z ? 1 : 2);
            int tall = e.x >= e.y && e.x >= e.z ? 0 : (e.y >= e.z ? 1 : 2);
            return 3 - thin - tall;
        }

        public void Hurt(float amount, Vector3 point, Vector3 normal)
        {
            if (Root != null)
            {
                Root.Hurt(amount, point, normal);
                return;
            }
            if (broken || amount <= 0f) return;
            if (Tilt && !tilted && damage + amount >= Health * 0.5f)
            {
                tilted = true;
                damage += amount;
                TiltNow(normal);
                return;
            }
            damage += amount;
            if (damage < Health) return;
            broken = true;
            Fall(point, normal);
        }

        /// <summary>A painting's first hit: it swings on its nail and hangs askew.</summary>
        void TiltNow(Vector3 normal)
        {
            try
            {
                var rend = GetComponent<Renderer>();
                if (rend == null) return;
                var b = rend.bounds;
                Vector3 pivot = new Vector3(b.center.x, b.max.y, b.center.z);
                Vector3 axis = normal.sqrMagnitude > 0.01f ? normal.normalized : transform.forward;
                float angle = UnityEngine.Random.Range(9f, 15f) * (UnityEngine.Random.value < 0.5f ? -1f : 1f);
                transform.RotateAround(pivot, axis, angle);
                transform.position += Vector3.down * 0.05f;
                if (!string.IsNullOrEmpty(Sound)) NuketownPlugin.PlayGameSound(Sound, pivot);
            }
            catch (Exception e)
            {
                NuketownPlugin.Mod.Log.Warning("Nuketown painting: " + e.Message);
            }
        }

        /// <summary>Off it comes: the prop becomes a physics object and falls.</summary>
        void Fall(Vector3 point, Vector3 normal)
        {
            float scale = Mathf.Clamp(NuketownPlugin.BoundsOf(gameObject).size.magnitude * 0.5f, 0.6f, 2.2f);
            NuketownPlugin.MakeFall(gameObject, point, normal, Push, 0.35f, Sound, scale);
            try
            {
                OnFall?.Invoke();
            }
            catch (Exception e)
            {
                NuketownPlugin.Mod.Log.Error("Nuketown hinged: " + e);
            }
        }
    }

    /// <summary>A prop that reacts to bullets without hanging: it topples, drops, scatters or
    /// bursts (Kind), or shorts out with sparks first. A part of the prop that carries one with
    /// Root set only forwards its hits to the root.</summary>
    public class NuketownKnockable : MonoBehaviour, IGetHit, IGetBluntHit
    {
        public float Health = 150f;
        public float DamagePerHit = 50f;
        public KnockStyle Kind = KnockStyle.Topple;
        public string Sound;
        public float Push = 1f;

        /// <summary>For Swing: how far above the prop its anchor is (the chain's length).</summary>
        public float SwingUp = 1.5f;

        public NuketownKnockable Root;

        public bool Broken { get { return Root != null ? Root.Broken : broken; } }
        public float Damage { get { return Root != null ? Root.Damage : damage; } }
        public event Action OnKnock;

        bool broken;
        float damage;

        public void OnHit(in HitSummary hit)
        {
            if (Root != null)
            {
                Root.Hurt(Root.DamagePerHit, hit.AveragePoint, hit.AverageNormal);
                return;
            }
            Hurt(DamagePerHit, hit.AveragePoint, hit.AverageNormal);
        }

        public void BluntHit(BluntHitSummary summary)
        {
            if (Root != null)
            {
                Root.Hurt(Root.DamagePerHit, summary.position, summary.normal);
                return;
            }
            Hurt(DamagePerHit, summary.position, summary.normal);
        }

        public void Hurt(float amount, Vector3 point, Vector3 normal)
        {
            if (Root != null)
            {
                Root.Hurt(amount, point, normal);
                return;
            }
            if (broken || amount <= 0f) return;
            damage += amount;
            if (damage < Health) return;
            broken = true;
            Knock(point, normal);
        }

        void Knock(Vector3 point, Vector3 normal)
        {
            try
            {
                Bounds b = NuketownPlugin.BoundsOf(gameObject);
                float scale = Mathf.Clamp(b.size.magnitude * 0.5f, 0.6f, 2.2f);
                if (Kind == KnockStyle.Burst)
                {
                    NuketownPlugin.I.SpawnLeafBurst(b.center, scale);
                    if (!string.IsNullOrEmpty(Sound)) NuketownPlugin.PlayGameSound(Sound, b.center);
                    UnityEngine.Object.Destroy(gameObject);
                    OnKnock?.Invoke();
                    return;
                }
                if (Kind == KnockStyle.Sparks)
                {
                    NuketownPlugin.I.Sparks(b.center, scale);
                    NuketownPlugin.Flash(b.center, 6f, 0.25f);
                    NuketownPlugin.PuffSmoke(b.center, 1.2f);
                }
                if (Kind == KnockStyle.Swing)
                {
                    Swing(point, normal, b);
                    OnKnock?.Invoke();
                    return;
                }
                if (Kind == KnockStyle.Pop)
                {
                    // off it comes: the part leaves its parent (a mannequin's head off its neck)
                    // and rolls away
                    transform.SetParent(null, true);
                    foreach (var w in GetComponentsInChildren<NuketownWatcher>()) w.enabled = false;
                }
                float down = Kind == KnockStyle.Scatter ? 0.1f : 0.35f;
                NuketownPlugin.MakeFall(gameObject, point, normal, Push, down, Sound, scale);
                OnKnock?.Invoke();
            }
            catch (Exception e)
            {
                NuketownPlugin.Mod.Log.Error("Nuketown knock: " + e);
            }
        }

        /// <summary>A swing's seat: it keeps hanging from the frame (a hinge joint at the top of
        /// its chains) and the hit pushes it, so it swings instead of falling off.</summary>
        void Swing(Vector3 point, Vector3 normal, Bounds b)
        {
            foreach (var c in GetComponentsInChildren<Collider>())
                if (c is MeshCollider mc) mc.convex = true;
            var rb = gameObject.GetComponent<Rigidbody>();
            if (rb == null) rb = gameObject.AddComponent<Rigidbody>();
            rb.mass = Mathf.Clamp(b.size.magnitude * 2f, 2f, 20f);
            rb.linearDamping = 0.4f;
            rb.angularDamping = 0.4f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;

            Vector3 world = new Vector3(b.center.x, b.max.y, b.center.z) + Vector3.up * SwingUp;
            var hinge = gameObject.GetComponent<HingeJoint>();
            if (hinge == null) hinge = gameObject.AddComponent<HingeJoint>();
            hinge.autoConfigureConnectedAnchor = false;
            hinge.connectedBody = null;              // the frame is part of the map
            hinge.anchor = transform.InverseTransformPoint(world);
            hinge.connectedAnchor = world;
            hinge.axis = transform.right;
            hinge.useLimits = true;
            hinge.limits = new JointLimits { min = -70f, max = 70f };

            Vector3 dir = normal.sqrMagnitude > 0.01f ? normal.normalized : transform.forward;
            rb.AddForceAtPosition(dir * Push * rb.mass * 1.2f, point, ForceMode.Impulse);
            if (!string.IsNullOrEmpty(Sound)) NuketownPlugin.PlayGameSound(Sound, point);
            if (gameObject.GetComponent<NuketownFall>() == null) gameObject.AddComponent<NuketownFall>();
        }
    }

    /// <summary>A prop that came down (the self-test looks for it).</summary>
    public class NuketownFall : MonoBehaviour { }

    /// <summary>A vehicle part that broke down: the wreck marker (the self-test looks for it).</summary>
    public class NuketownWreck : MonoBehaviour { }

    /// <summary>A wreck's smoke plume (the self-test looks for it).</summary>
    public class NuketownSmoke : MonoBehaviour { }

    /// <summary>The explosion burst's root (the self-test looks for it).</summary>
    public class NuketownBurst : MonoBehaviour { }

    /// <summary>A destroyed prop's dust burst (the self-test looks for it).</summary>
    public class NuketownPropBurst : MonoBehaviour { }

    /// <summary>Destroys its GameObject after Life seconds (the explosion burst's cleanup).</summary>
    public class NuketownTimed : MonoBehaviour
    {
        public float Life = 6f;
        float t;

        void Update()
        {
            t += Time.deltaTime;
            if (t >= Life) Destroy(gameObject);
        }
    }

    /// <summary>A short-lived light: the stand-in explosion flash when the game has no effect to name.</summary>
    public class NuketownFlash : MonoBehaviour
    {
        public float Intensity = 8f;
        public float Life = 0.35f;
        float t;
        Light l;

        void Awake()
        {
            l = GetComponent<Light>();
        }

        void Update()
        {
            t += Time.deltaTime;
            if (l != null) l.intensity = Mathf.Lerp(Intensity, 0f, t / Life);
            if (t >= Life) Destroy(gameObject);
        }
    }

    /// <summary>A mannequin head that slowly turns to watch the player when they come near. It
    /// turns about its own middle, so it turns in place wherever its pivot is.</summary>
    public class NuketownWatcher : MonoBehaviour
    {
        public float Range = 12f;
        public float TurnSpeed = 35f;

        Transform player;
        Renderer rend;

        void LateUpdate()
        {
            if (player == null)
            {
                var p = Singleton<Player>.I;
                if (p == null) return;
                player = p.transform;
            }
            Vector3 to = player.position - transform.position;
            to.y = 0f;
            if (to.sqrMagnitude > Range * Range || to.sqrMagnitude < 0.01f) return;

            if (rend == null) rend = GetComponent<Renderer>();
            Vector3 pivot = transform.position;
            Vector3 centre = rend != null ? rend.bounds.center : pivot;

            Quaternion oldRot = transform.rotation;
            Quaternion newRot = Quaternion.RotateTowards(oldRot,
                Quaternion.LookRotation(to, Vector3.up), TurnSpeed * Time.deltaTime);
            if (newRot == oldRot) return;

            Quaternion delta = newRot * Quaternion.Inverse(oldRot);
            transform.rotation = newRot;
            Vector3 centreAfter = pivot + delta * (centre - pivot);
            transform.position = pivot + (centre - centreAfter);
        }
    }

    /// <summary>A light that blinks for a while, then goes away (a car alarm's flashers).</summary>
    public class NuketownBlinker : MonoBehaviour
    {
        public float Life = 5f;
        public float Interval = 0.3f;

        Light lamp;
        float born, next;

        void Awake()
        {
            lamp = GetComponent<Light>();
            born = Time.time;
            next = Time.time;
        }

        void Update()
        {
            if (Time.time - born >= Life)
            {
                Destroy(gameObject);
                return;
            }
            if (Time.time < next) return;
            next = Time.time + Interval;
            if (lamp != null) lamp.enabled = !lamp.enabled;
        }
    }

    /// <summary>A piece of the map that reacts to bullets: dust, a small see-through hole where a
    /// wall was hit, a breach that lets bullets through for a few seconds, and - for small pieces
    /// - breaking off with debris.</summary>
    public class NuketownWall : MonoBehaviour, IGetHit, IGetBluntHit
    {
        public float Health = 600f;
        public float DamagePerHit = 50f;
        public bool Breakable;
        public bool Effects = true;
        public bool Breach = true;
        public bool Destruction = true;

        /// <summary>True for wood, plaster and the like: bullets cut see-through holes. False for
        /// concrete, brick, metal and the like: bullets chip the surface instead.</summary>
        public bool Weak = true;

        /// <summary>The piece's own renderer, for the bounds test when a hole is cut nearby.</summary>
        internal MeshRenderer Rend;

        float damage;
        bool broken;
        NuketownWallHoles holes;
        NuketownWallBreach breach;

        public void OnHit(in HitSummary hit)
        {
            bool jagged;
            float size = NuketownPlugin.HoleSize(hit, out jagged);
            Hurt(DamagePerHit, hit.AverageNormal, hit.AveragePoint, size,
                 NuketownPlugin.Hot(hit), false, jagged);
        }

        public void BluntHit(BluntHitSummary summary)
        {
            Hurt(DamagePerHit, Vector3.up, transform.position, 0f, false, false, false);
        }

        void Hurt(float amount, Vector3 normal, Vector3 point, float size, bool hot, bool boom, bool jagged)
        {
            if (broken || amount <= 0f) return;
            bool wallish = Mathf.Abs(normal.y) < 0.6f;
            if (wallish)
            {
                if (Effects && size > 0f)
                {
                    if (holes == null)
                    {
                        holes = gameObject.AddComponent<NuketownWallHoles>();
                        holes.Life = NuketownPlugin.HoleSeconds.Value;
                        holes.MaxHoles = NuketownPlugin.HoleLimit.Value;
                        holes.Cut = Weak;
                    }
                    float seed = UnityEngine.Random.Range(0f, 17f);
                    if (holes.Punch(point, normal, size, hot, boom, seed, jagged))
                        NuketownPlugin.CutNearbyWalls(this, point, normal, size, seed, jagged);
                }
                if (Breach)
                {
                    if (breach == null) breach = gameObject.AddComponent<NuketownWallBreach>();
                    else breach.Extend();
                }
            }
            if (!Breakable || !Destruction) return;
            damage += amount;
            if (damage < Health) return;
            broken = true;
            Break();
        }

        /// <summary>An explosion's mark on this piece: a bigger jagged hole with burn marks and
        /// smoke, and the blast counts against the piece's health.</summary>
        public void Blast(Vector3 point, Vector3 normal)
        {
            if (broken) return;
            if (Effects)
            {
                if (holes == null)
                {
                    holes = gameObject.AddComponent<NuketownWallHoles>();
                    holes.Life = NuketownPlugin.HoleSeconds.Value;
                    holes.MaxHoles = NuketownPlugin.HoleLimit.Value;
                    holes.Cut = Weak;
                }
                float size = UnityEngine.Random.Range(0.24f, 0.42f);
                float seed = UnityEngine.Random.Range(0f, 17f);
                if (holes.Punch(point, normal, size, true, true, seed, true))
                    NuketownPlugin.CutNearbyWalls(this, point, normal, size, seed, true);
            }
            if (Breakable && Destruction)
            {
                damage += 400f;
                if (damage >= Health)
                {
                    broken = true;
                    Break();
                }
            }
        }

        /// <summary>A hole punched in a piece next to this one: cut the same small cylinder
        /// here too, so the hole goes through the wall's other face. No mark of its own.</summary>
        internal void NeighborCut(Vector3 point, Vector3 normal, float size, float seed, bool jagged)
        {
            if (holes == null)
            {
                holes = gameObject.AddComponent<NuketownWallHoles>();
                holes.Life = NuketownPlugin.HoleSeconds.Value;
                holes.MaxHoles = NuketownPlugin.HoleLimit.Value;
                holes.Cut = Weak;
            }
            holes.AddCutFromNeighbor(point, normal, size, seed, jagged);
        }

        void OnDestroy()
        {
            NuketownPlugin.UnregisterWall(this);
        }

        void Break()
        {
            try
            {
                var mr = GetComponent<MeshRenderer>();
                var at = mr != null ? mr.bounds.center : transform.position;
                string sound = NuketownPlugin.ConcreteDebrisSound;
                if (mr != null)
                {
                    foreach (var m in mr.sharedMaterials)
                    {
                        if (m == null) continue;
                        string n = m.name.ToLowerInvariant();
                        if (n.Contains("wood"))
                        {
                            sound = NuketownPlugin.WoodDebrisSound;
                            break;
                        }
                        if (n.Contains("metal") || n.Contains("steel"))
                        {
                            sound = NuketownPlugin.MetalDebrisSound;
                            break;
                        }
                    }
                }
                NuketownPlugin.PlayGameSound(sound, at);
                if (NuketownPlugin.I != null) NuketownPlugin.I.SpawnPropBurst(at, 2.4f);
                Destroy(gameObject);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
        }
    }

    /// <summary>A wall's bullet marks. A weak piece (wood, plaster) gets a jagged see-through
    /// hole: the piece's material is replaced with a copy on the hole shader
    /// (Hidden/Nuketown/HoleCut from nuketown-holes.bundle), which discards the pixels inside
    /// each hole's small cylinder - so the hole is in the wall's own surface, and a hole can
    /// never open in a wall behind it. A solid piece (concrete, brick) gets a chipped scuff
    /// instead, drawn over the same surface. A hole also cuts the pieces right behind the hit
    /// through NuketownPlugin.CutNearbyWalls, so the hole really goes through the wall, and
    /// every hole gets a sleeve, so it reads as a hole with depth: the sleeve's rim follows
    /// the same jagged formula the shader cuts with, evaluated the same way, so it lines the
    /// hole's edge exactly (its own material asks for a cut a hair smaller, so the rim is not
    /// eaten by its own hole); its faces point along the hole's axis, so a hole punched over it
    /// cuts the sleeve away there and two touching holes never show crossing sleeves; it runs
    /// through every wall surface the hole cuts (the last one along the shot), so a fence of
    /// boards at slightly different depths still reads as one tunnel; and it is dressed in the
    /// shot piece's own material, half darkened, so the hole's inside is the material of what
    /// was shot. Every mark has its own life; when the last one goes, the piece gets its own
    /// material back.</summary>
    public class NuketownWallHoles : MonoBehaviour
    {
        public float Life = 3f;
        public int MaxHoles = 8;

        /// <summary>True: this piece's own hits cut see-through holes. False: they only chip.
        /// (A piece is still cut when a hole is punched in the piece next to it.)</summary>
        public bool Cut = true;

        const int MaxCuts = 100;   // the hole shader's array

        /// <summary>One mark on the wall: where it is, whether it cuts, and the meshes it drew.</summary>
        class Mark
        {
            internal bool Cuts;
            internal Vector3 Pos;
            internal Vector3 Nrm;
            internal float Radius;
            internal float Seed;
            internal float Jag;
            internal float Born;
            internal GameObject[] Visuals;
            internal Mesh TubeMesh;
        }

        MeshRenderer[] rends;
        Material[][] originals;
        Material[][] holed;
        readonly List<Mark> marks = new List<Mark>();
        Material scorchMat;
        Material sootLightMat;
        Material tubeMat;
        Material sourceMat;
        bool swapped;
        bool restored;
        static bool holeLogged;
        static bool readBackLogged;
        static int depthLogged;

        static Mesh[] jagged;
        static Mesh[] rings;
        static Texture2D packedSolid;
        static readonly Vector4[] cutPos = new Vector4[MaxCuts];
        static readonly Vector4[] cutNrm = new Vector4[MaxCuts];
        static readonly Vector4[] cutJag = new Vector4[MaxCuts];
        static readonly List<GameObject> scratchVisuals = new List<GameObject>(4);

        /// <summary>A jagged disc, one of eight shapes, for the chips.</summary>
        static Mesh Jagged()
        {
            if (jagged == null)
            {
                jagged = new Mesh[8];
                for (int k = 0; k < jagged.Length; k++) jagged[k] = MakeJagged(k);
            }
            return jagged[UnityEngine.Random.Range(0, jagged.Length)];
        }

        static Mesh MakeJagged(int seed)
        {
            var rng = new System.Random(seed * 7919 + 13);
            const int n = 22;
            var verts = new Vector3[n + 1];
            var uvs = new Vector2[n + 1];
            var tris = new int[n * 3];
            verts[0] = Vector3.zero;
            uvs[0] = new Vector2(0.5f, 0.5f);
            for (int i = 0; i < n; i++)
            {
                float a = (i + (float)rng.NextDouble() * 0.45f) * Mathf.PI * 2f / n;
                float r = 0.5f * (0.6f + (float)rng.NextDouble() * 0.8f);
                float x = Mathf.Cos(a) * r;
                float y = Mathf.Sin(a) * r;
                verts[i + 1] = new Vector3(x, y, 0f);
                uvs[i + 1] = new Vector2(x + 0.5f, y + 0.5f);
                tris[i * 3] = 0;
                tris[i * 3 + 1] = (i + 1) % n + 1;
                tris[i * 3 + 2] = i + 1;
            }
            var m = new Mesh { name = "Nuketown hole " + seed };
            m.vertices = verts;
            m.uv = uvs;
            m.triangles = tris;
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        /// <summary>A jagged ring, one of eight shapes, for the burn marks: its middle is open,
        /// so the hole stays see-through with the soot lying around it.</summary>
        static Mesh JaggedRing()
        {
            if (rings == null)
            {
                rings = new Mesh[8];
                for (int k = 0; k < rings.Length; k++) rings[k] = MakeJaggedRing(k);
            }
            return rings[UnityEngine.Random.Range(0, rings.Length)];
        }

        static Mesh MakeJaggedRing(int seed)
        {
            var rng = new System.Random(seed * 7919 + 13);
            const int n = 22;
            const float inner = 0.24f;
            var verts = new Vector3[n * 2];
            var uvs = new Vector2[n * 2];
            var tris = new int[n * 6];
            for (int i = 0; i < n; i++)
            {
                float a = (i + (float)rng.NextDouble() * 0.45f) * Mathf.PI * 2f / n;
                float ro = 0.5f * (0.6f + (float)rng.NextDouble() * 0.8f);
                float xo = Mathf.Cos(a) * ro, yo = Mathf.Sin(a) * ro;
                float xi = Mathf.Cos(a) * inner, yi = Mathf.Sin(a) * inner;
                verts[i * 2] = new Vector3(xi, yi, 0f);
                verts[i * 2 + 1] = new Vector3(xo, yo, 0f);
                uvs[i * 2] = new Vector2(xi + 0.5f, yi + 0.5f);
                uvs[i * 2 + 1] = new Vector2(xo + 0.5f, yo + 0.5f);
                int b = (i + 1) % n * 2;
                tris[i * 6] = i * 2;
                tris[i * 6 + 1] = i * 2 + 1;
                tris[i * 6 + 2] = b;
                tris[i * 6 + 3] = b;
                tris[i * 6 + 4] = i * 2 + 1;
                tris[i * 6 + 5] = b + 1;
            }
            var m = new Mesh { name = "Nuketown burn ring " + seed };
            m.vertices = verts;
            m.uv = uvs;
            m.triangles = tris;
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        /// <summary>The sleeve inside one hole: a short tube whose rim is the same jagged edge
        /// the shader cuts, from the same formula evaluated on the rim's own directions, with
        /// every normal along the hole's axis - so another hole punched over it cuts the sleeve
        /// away there too, and two touching holes never show crossing sleeves. The sleeve's own
        /// material asks for a cut a hair smaller (_HoleBias), so the rim is not eaten by its
        /// own hole and lines the cut's edge exactly. Finer than the eye at 160 segments.</summary>
        static Mesh MakeTubeMesh(Quaternion rot, float radius, float seed, float depth, float jag)
        {
            const int n = 160;
            const float UvMeters = 2.6f;    // a texture unit of the map: its UVs run in meters-ish
            // a patch of the piece's own texture from somewhere in its middle, a different
            // spot for every hole, so the sleeve reads as the material and never as a bare edge
            float uvU = ((seed * 0.618f) % 1f) * 0.4f;
            float uvV = ((seed * 0.382f) % 1f) * 0.4f;
            var verts = new Vector3[n * 2];
            var normals = new Vector3[n * 2];
            var uvs = new Vector2[n * 2];
            var tris = new int[n * 6];
            for (int i = 0; i < n; i++)
            {
                float a = i * Mathf.PI * 2f / n;
                Vector3 dir = rot * new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
                float wobble = Mathf.Sin(dir.x * 21.7f + seed)
                             + Mathf.Sin(dir.y * 27.3f + seed * 1.7f)
                             + Mathf.Sin(dir.z * 32.9f + seed * 2.3f);
                float r = radius * (1f + jag * wobble);
                float x = Mathf.Cos(a) * r;
                float y = Mathf.Sin(a) * r;
                verts[i] = new Vector3(x, y, 0f);          // the near rim, at the wall's face
                verts[i + n] = new Vector3(x, y, -1f);     // the far rim, inside the wall
                normals[i] = Vector3.forward;
                normals[i + n] = Vector3.forward;
                float u = i / (float)n * (2f * Mathf.PI * radius / UvMeters);
                uvs[i] = new Vector2(u + uvU, uvV);
                uvs[i + n] = new Vector2(u + uvU, Mathf.Max(depth, 0.002f) / UvMeters + uvV);
            }
            for (int i = 0; i < n; i++)
            {
                int a = i, b = (i + 1) % n, c = i + n, d = (i + 1) % n + n;
                tris[i * 6] = a;
                tris[i * 6 + 1] = c;
                tris[i * 6 + 2] = b;
                tris[i * 6 + 3] = b;
                tris[i * 6 + 4] = c;
                tris[i * 6 + 5] = d;
            }
            var m = new Mesh { name = "Nuketown hole depth" };
            m.vertices = verts;
            m.normals = normals;
            m.uv = uvs;
            m.triangles = tris;
            m.RecalculateBounds();
            return m;
        }

        /// <summary>The piece's material nearest a point: the surface that was hit, so the
        /// sleeve is dressed in the material of what was shot (a piece can hold several).</summary>
        Material SourceNear(Vector3 point)
        {
            if (rends == null) return sourceMat;
            Material best = sourceMat;
            float bestD = float.MaxValue;
            for (int i = 0; i < rends.Length; i++)
            {
                if (rends[i] == null) continue;
                var mats = originals != null && originals[i] != null ? originals[i] : rends[i].sharedMaterials;
                if (mats == null || mats.Length == 0 || mats[0] == null) continue;
                float d = rends[i].bounds.SqrDistance(point);
                if (d >= bestD) continue;
                bestD = d;
                best = mats[0];
            }
            return best;
        }

        /// <summary>The hole's depth: a sleeve on the hole shader, dressed in the shot piece's
        /// own material (its map, half darkened - the inside of a hole is the material, in
        /// shadow), drawn both ways, so a hole punched over it cuts it away there and two
        /// holes' sleeves never cross.</summary>
        Material TubeMaterial(Material source)
        {
            if (tubeMat != null) return tubeMat;
            var shader = NuketownPlugin.HoleShader;
            if (shader == null) return null;
            if (source != null) sourceMat = source;
            tubeMat = new Material(shader) { name = "Nuketown hole depth" };
            if (sourceMat != null && sourceMat.HasProperty("_BaseMap"))
            {
                tubeMat.SetTexture("_BaseMap", sourceMat.GetTexture("_BaseMap"));
                tubeMat.SetTextureScale("_BaseMap", sourceMat.GetTextureScale("_BaseMap"));
                tubeMat.SetTextureOffset("_BaseMap", sourceMat.GetTextureOffset("_BaseMap"));
            }
            else tubeMat.SetTexture("_BaseMap", Texture2D.whiteTexture);
            var tint = new Color(0.28f, 0.26f, 0.24f, 1f);
            if (sourceMat != null && sourceMat.HasProperty("_BaseColor"))
            {
                var c = sourceMat.GetColor("_BaseColor");
                tint = new Color(c.r * 0.6f, c.g * 0.6f, c.b * 0.6f, 1f);
            }
            tubeMat.SetColor("_BaseColor", tint);
            var pbr = sourceMat != null && sourceMat.HasProperty("_PbrMap") ? sourceMat.GetTexture("_PbrMap") : null;
            tubeMat.SetTexture("_PbrMap", pbr != null ? pbr : (Texture)PackedSolid());
            tubeMat.SetFloat("_Cull", 0f);
            tubeMat.SetFloat("_HoleBias", 0.0006f);   // its own rim sits on the cut's edge
            tubeMat.SetFloat("_HoleCount", 0f);
            tubeMat.renderQueue = 2000;
            return tubeMat;
        }

        /// <summary>A 2x2 packed map, occlusion 1, roughness 1, metal 0: the sleeve is matte
        /// dark, not metal.</summary>
        static Texture2D PackedSolid()
        {
            if (packedSolid != null) return packedSolid;
            packedSolid = new Texture2D(2, 2, TextureFormat.RGBA32, false) { name = "Nuketown hole packed" };
            var c = new Color(1f, 1f, 0f, 1f);
            packedSolid.SetPixels(new[] { c, c, c, c });
            packedSolid.Apply();
            return packedSolid;
        }

        /// <summary>Soot, blended over the wall: the burn marks and the chips.</summary>
        Material ScorchMaterial()
        {
            return SootMaterial(0.72f, ref scorchMat);
        }

        /// <summary>A lighter soot, for the scatter's variety.</summary>
        Material SootLightMaterial()
        {
            return SootMaterial(0.38f, ref sootLightMat);
        }

        Material SootMaterial(float alpha, ref Material cache)
        {
            if (cache != null) return cache;
            if (sourceMat == null) return null;
            var m = new Material(sourceMat) { name = "Nuketown soot" };
            Set(m, "_Surface", 1f);
            Set(m, "_Blend", 0f);
            Set(m, "_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            Set(m, "_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            Set(m, "_ZWrite", 0f);
            Set(m, "_Cull", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            var soot = new Color(0.05f, 0.04f, 0.035f, alpha);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", soot);
            if (m.HasProperty("_Color")) m.SetColor("_Color", soot);
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", null);
            if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", null);
            m.renderQueue = 2003;
            cache = m;
            return m;
        }

        static void Set(Material m, string name, float value)
        {
            if (m.HasProperty(name)) m.SetFloat(name, value);
        }

        /// <summary>The piece's material on the hole shader: the same maps and values, so the
        /// wall looks the same, with the hole list ready to take its cuts.</summary>
        static Material MakeHoleMaterial(Material source)
        {
            if (source == null || NuketownPlugin.HoleShader == null) return null;
            var m = new Material(NuketownPlugin.HoleShader) { name = source.name + " (holes)" };
            if (source.HasProperty("_BaseMap"))
            {
                m.SetTexture("_BaseMap", source.GetTexture("_BaseMap"));
                m.SetTextureScale("_BaseMap", source.GetTextureScale("_BaseMap"));
                m.SetTextureOffset("_BaseMap", source.GetTextureOffset("_BaseMap"));
            }
            if (source.HasProperty("_BaseColor")) m.SetColor("_BaseColor", source.GetColor("_BaseColor"));
            if (source.HasProperty("_PbrMap")) m.SetTexture("_PbrMap", source.GetTexture("_PbrMap"));
            if (source.HasProperty("_Cutoff")) m.SetFloat("_Cutoff", source.GetFloat("_Cutoff"));
            if (source.HasProperty("_Cull")) m.SetFloat("_Cull", source.GetFloat("_Cull"));
            if (source.IsKeywordEnabled("_ALPHATEST_ON")) m.EnableKeyword("_ALPHATEST_ON");
            m.SetFloat("_HoleBias", 0f);
            m.SetFloat("_HoleCount", 0f);
            m.renderQueue = 2000;
            return m;
        }

        /// <summary>True for a material the hole shader can draw: opaque surfaces. A transparent
        /// one (glass, a screen) is left as it is.</summary>
        static bool IsOpaque(Material m)
        {
            if (m == null) return false;
            if (m.IsKeywordEnabled("_SURFACE_TYPE_TRANSPARENT")) return false;
            if (m.HasProperty("_Surface") && m.GetFloat("_Surface") > 0.5f) return false;
            return true;
        }

        void Awake()
        {
            rends = GetComponentsInChildren<MeshRenderer>();
            originals = new Material[rends.Length][];
            holed = new Material[rends.Length][];
            for (int i = 0; i < rends.Length; i++)
            {
                if (rends[i] == null) continue;
                var mats = rends[i].sharedMaterials;
                originals[i] = mats;
                if (sourceMat != null) continue;
                for (int j = 0; j < mats.Length; j++)
                    if (mats[j] != null) { sourceMat = mats[j]; break; }
            }
        }

        /// <summary>Puts the piece's materials on the hole shader, once, the first time a hole is
        /// cut into or through it. Every opaque material gets a copy with the same maps; a
        /// transparent one stays.</summary>
        void EnsureCutMaterials()
        {
            if (swapped || NuketownPlugin.HoleShader == null || rends == null) return;
            for (int i = 0; i < rends.Length; i++)
            {
                if (rends[i] == null) continue;
                var mats = rends[i].sharedMaterials;
                var copy = new Material[mats.Length];
                bool any = false;
                for (int j = 0; j < mats.Length; j++)
                {
                    copy[j] = mats[j];
                    if (!IsOpaque(mats[j])) continue;
                    var made = MakeHoleMaterial(mats[j]);
                    if (made != null) { copy[j] = made; any = true; }
                }
                if (!any) continue;
                if (originals[i] == null) originals[i] = mats;
                holed[i] = copy;
                rends[i].sharedMaterials = copy;
            }
            swapped = true;
        }

        /// <summary>The holes the shader should cut right now: this piece's cuts, into the arrays
        /// the material reads (the newest when there are more than the shader's array).</summary>
        void ApplyCuts()
        {
            if (holed == null) return;
            int n = 0;
            for (int i = marks.Count - 1; i >= 0 && n < MaxCuts; i--)
            {
                var m = marks[i];
                if (!m.Cuts) continue;
                cutPos[n] = new Vector4(m.Pos.x, m.Pos.y, m.Pos.z, m.Radius);
                cutNrm[n] = new Vector4(m.Nrm.x, m.Nrm.y, m.Nrm.z, m.Seed);
                cutJag[n] = new Vector4(m.Jag, 0f, 0f, 0f);
                n++;
            }
            for (int i = n; i < MaxCuts; i++)
            {
                cutPos[i] = Vector4.zero;
                cutNrm[i] = Vector4.zero;
                cutJag[i] = Vector4.zero;
            }
            if (tubeMat != null && tubeMat.shader == NuketownPlugin.HoleShader)
            {
                tubeMat.SetVectorArray("_HolePos", cutPos);
                tubeMat.SetVectorArray("_HoleNrm", cutNrm);
                tubeMat.SetVectorArray("_HoleJag", cutJag);
                tubeMat.SetFloat("_HoleCount", n);
            }
            for (int i = 0; i < holed.Length; i++)
            {
                if (holed[i] == null) continue;
                for (int j = 0; j < holed[i].Length; j++)
                {
                    var mat = holed[i][j];
                    if (mat == null || mat.shader != NuketownPlugin.HoleShader) continue;
                    mat.SetVectorArray("_HolePos", cutPos);
                    mat.SetVectorArray("_HoleNrm", cutNrm);
                    mat.SetVectorArray("_HoleJag", cutJag);
                    mat.SetFloat("_HoleCount", n);
                }
            }
            if (!readBackLogged && n > 0 && holed.Length > 0 && holed[0] != null && holed[0].Length > 0)
            {
                var probe = holed[0][0];
                if (probe == null || probe.shader != NuketownPlugin.HoleShader) return;
                readBackLogged = true;
                try
                {
                    var back = new List<Vector4>();
                    probe.GetVectorArray("_HolePos", back);
                    NuketownPlugin.Mod.Log.Info("Nuketown walls: " + n + " hole(s) set on a wall (" +
                        back.Count + " read back, first at " +
                        (back.Count > 0 ? back[0].ToString("F2") : "nowhere") + ").");
                }
                catch (Exception e)
                {
                    NuketownPlugin.Mod.Log.WarningOnce("holes-readback",
                        "Nuketown walls: the hole list could not be read back: " + e.Message);
                }
            }
        }

        int CountCuts()
        {
            int n = 0;
            for (int i = 0; i < marks.Count; i++) if (marks[i].Cuts) n++;
            return n;
        }

        /// <summary>Drops a mark and whatever it drew.</summary>
        void Drop(int index)
        {
            var m = marks[index];
            marks.RemoveAt(index);
            if (m.TubeMesh != null) Destroy(m.TubeMesh);
            if (m.Visuals == null) return;
            for (int i = 0; i < m.Visuals.Length; i++)
                if (m.Visuals[i] != null) Destroy(m.Visuals[i]);
        }

        /// <summary>Keeps the piece's list within the settings: the marks the config allows, and
        /// the cuts the shader's array holds (the oldest go first).</summary>
        void Trim()
        {
            int most = Mathf.Max(1, MaxHoles);
            while (marks.Count > most) Drop(0);
            for (int i = 0; i < marks.Count && CountCuts() > MaxCuts; i++)
            {
                if (!marks[i].Cuts) continue;
                Drop(i);
                i--;
            }
        }

        /// <summary>Marks the wall where the bullet met it: a jagged see-through hole in a weak
        /// piece, or a chipped scuff in a solid one - both sized by the round - and, for a hot
        /// round or a blast, burn marks around it and a little smoke. True when this made a cut,
        /// so the pieces right behind the wall should be cut too (with the same shape seed, so
        /// every layer's hole lines up).</summary>
        public bool Punch(Vector3 point, Vector3 normal, float size, bool hot, bool boom, float seed, bool jagged)
        {
            try
            {
                size = Mathf.Max(size, 0.002f);
                float jag = jagged ? 0.13f : 0f;
                bool cut = Cut && NuketownPlugin.HoleShader != null;
                if (!holeLogged)
                {
                    holeLogged = true;
                    NuketownPlugin.Mod.Log.Info("Nuketown walls: the first bullet mark was made (" +
                        (cut ? "cut" : "chip") + ", the hole shader is " +
                        (NuketownPlugin.HoleShader != null ? "loaded" : "missing") + ").");
                }
                if (cut) EnsureCutMaterials();

                float radius = size * 0.5f;
                var rot = Quaternion.LookRotation(normal, Vector3.up);
                scratchVisuals.Clear();
                Mesh tubeMesh = null;
                float depth = 0.002f;
                int layers = 0;
                if (cut)
                {
                    depth = CutDepth(point, normal, out layers);
                    AddVisual(MakeTube(point, normal, rot, radius, seed, depth, jag, out tubeMesh));
                }
                else AddVisual(MakeChip(point, normal, rot, size));
                if (hot || boom)
                {
                    MakeSoot(point, normal, size, boom);
                    NuketownPlugin.PuffSmoke(point + normal * 0.05f, boom ? 1.6f : 1f);
                }

                marks.Add(new Mark
                {
                    Cuts = cut,
                    Pos = point,
                    Nrm = normal.normalized,
                    Radius = radius,
                    Seed = seed,
                    Jag = jag,
                    Born = Time.time,
                    Visuals = scratchVisuals.Count > 0 ? scratchVisuals.ToArray() : null,
                    TubeMesh = tubeMesh,
                });
                Trim();
                if (cut) ApplyCuts();
                if (cut && depthLogged < 6)
                {
                    depthLogged++;
                    NuketownPlugin.Mod.Log.Info("Nuketown walls: hole sleeve " + (depth * 100f).ToString("F1") +
                        " cm deep, " + layers + " wall surface(s) behind the hit.");
                }
                return cut;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                return false;
            }
        }

        static void AddVisual(GameObject go)
        {
            if (go != null) scratchVisuals.Add(go);
        }

        GameObject MakeTube(Vector3 point, Vector3 normal, Quaternion rot, float radius, float seed, float depth, float jag, out Mesh mesh)
        {
            mesh = null;
            var mat = TubeMaterial(SourceNear(point));
            if (mat == null) return null;
            mesh = MakeTubeMesh(rot, radius, seed, depth, jag);
            var go = new GameObject("nuketown hole depth");
            go.layer = 2;   // Ignore Raycast
            go.transform.position = point + normal * 0.001f;
            go.transform.rotation = rot;
            go.transform.localScale = new Vector3(1f, 1f, depth);
            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.lightmapIndex = 0xFFFF;      // no lightmap: the mark takes the level's light probes
            mr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.BlendProbes;
            return go;
        }

        /// <summary>How deep the sleeve should run: through every surface of the map the hole
        /// cuts - the last wall piece along the shot within the cut's own reach. A fence of
        /// boards at slightly different depths, or a wall whose far side is another material's
        /// piece, gets one sleeve spanning them all, so the hole reads as one tunnel through
        /// the geometry. 2 mm when no wall piece is behind (a lone plane).</summary>
        float CutDepth(Vector3 point, Vector3 normal, out int layers)
        {
            layers = 0;
            try
            {
                bool was = Physics.queriesHitBackfaces;
                Physics.queriesHitBackfaces = true;    // a far face is met from its inside
                var hits = Physics.RaycastAll(point - normal * 0.001f, -normal, 0.55f,
                                              Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                Physics.queriesHitBackfaces = was;
                float deepest = -1f;
                for (int i = 0; i < hits.Length; i++)
                {
                    var h = hits[i];
                    if (h.collider == null || h.distance <= 0.0005f) continue;
                    if (h.collider.GetComponentInParent<NuketownWall>() == null) continue;
                    layers++;
                    if (h.distance > deepest) deepest = h.distance;
                }
                if (deepest < 0f) return 0.002f;
                return Mathf.Clamp(deepest, 0.002f, 0.45f);
            }
            catch (Exception)
            {
                return 0.002f;
            }
        }

        GameObject MakeChip(Vector3 point, Vector3 normal, Quaternion rot, float size)
        {
            var mat = ScorchMaterial();
            if (mat == null) return null;
            var go = new GameObject("nuketown chip");
            go.layer = 2;   // Ignore Raycast
            go.transform.position = point + normal * 0.004f;
            go.transform.rotation = rot;
            go.transform.localScale = Vector3.one * size * 0.9f;
            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = Jagged();
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.lightmapIndex = 0xFFFF;      // no lightmap: the mark takes the level's light probes
            mr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.BlendProbes;
            return go;
        }

        /// <summary>The burn marks around a hole: a scatter of small soot blobs, each one
        /// raycast onto the surface itself, so the burn follows the geometry (bricks, boards at
        /// different depths) instead of hovering over it as one flat ring.</summary>
        void MakeSoot(Vector3 point, Vector3 normal, float size, bool boom)
        {
            var dark = ScorchMaterial();
            var light = SootLightMaterial();
            if (dark == null) return;
            var rot = Quaternion.LookRotation(normal, Vector3.up);
            var t1 = rot * Vector3.right;
            var t2 = rot * Vector3.up;
            int count = boom ? UnityEngine.Random.Range(9, 14) : UnityEngine.Random.Range(5, 9);
            float spread = size * (boom ? 2.0f : 1.5f);
            for (int i = 0; i < count; i++)
            {
                float a = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
                float d = UnityEngine.Random.Range(0.45f, 1f) * spread;
                var around = point + (t1 * Mathf.Cos(a) + t2 * Mathf.Sin(a)) * d;
                if (!Physics.Raycast(around + normal * 0.06f, -normal, out var hit, 0.15f,
                                     Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                    continue;   // no surface right there (a gap or an edge): no soot in the air
                var go = new GameObject("nuketown soot");
                go.layer = 2;   // Ignore Raycast
                go.transform.position = hit.point + hit.normal * 0.004f;
                go.transform.rotation = Quaternion.LookRotation(hit.normal, Vector3.up) *
                                        Quaternion.Euler(0f, 0f, UnityEngine.Random.Range(0f, 360f));
                go.transform.localScale = Vector3.one * size * UnityEngine.Random.Range(0.22f, 0.5f);
                var mf = go.AddComponent<MeshFilter>();
                mf.sharedMesh = Jagged();
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = light != null && UnityEngine.Random.value < 0.45f ? light : dark;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                mr.lightmapIndex = 0xFFFF;      // no lightmap: the mark takes the level's light probes
                mr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.BlendProbes;
                scratchVisuals.Add(go);
            }
        }

        /// <summary>A hole cut in a piece next to this one: the same small cylinder is cut here
        /// too (the wall's other face, or the layer right behind), with the same shape seed, so
        /// every layer's hole is the same jagged shape and they line up. No mark of its own.</summary>
        internal void AddCutFromNeighbor(Vector3 point, Vector3 normal, float size, float seed, bool jagged)
        {
            if (NuketownPlugin.HoleShader == null) return;
            for (int i = marks.Count - 1; i >= 0; i--)
            {
                var m = marks[i];
                if (!m.Cuts) continue;
                if ((m.Pos - point).sqrMagnitude < 0.0009f) return;   // 3 cm: the same hole, again
            }
            EnsureCutMaterials();
            marks.Add(new Mark
            {
                Cuts = true,
                Pos = point,
                Nrm = normal.normalized,
                Radius = Mathf.Max(size, 0.002f) * 0.5f,
                Seed = seed,
                Jag = jagged ? 0.13f : 0f,
                Born = Time.time,
            });
            Trim();
            ApplyCuts();
        }

        void Update()
        {
            float now = Time.time;
            bool cutGone = false;
            for (int i = marks.Count - 1; i >= 0; i--)
            {
                if (now - marks[i].Born < Life) continue;
                if (marks[i].Cuts) cutGone = true;
                Drop(i);
            }
            if (cutGone) ApplyCuts();
            if (marks.Count == 0)
            {
                Restore();
                Destroy(this);
            }
        }

        void OnDestroy()
        {
            Restore();
            for (int i = 0; i < marks.Count; i++)
                if (marks[i].TubeMesh != null) Destroy(marks[i].TubeMesh);
            marks.Clear();
        }

        /// <summary>Gives the piece its own materials back when its last mark is gone.</summary>
        void Restore()
        {
            if (restored) return;
            restored = true;
            if (rends == null) return;
            for (int i = 0; i < rends.Length; i++)
            {
                if (rends[i] == null) continue;
                if (originals != null && originals[i] != null) rends[i].sharedMaterials = originals[i];
                if (holed == null || holed[i] == null) continue;
                for (int j = 0; j < holed[i].Length; j++)
                {
                    var mat = holed[i][j];
                    if (mat != null && mat.shader == NuketownPlugin.HoleShader) Destroy(mat);
                }
            }
            if (tubeMat != null) { Destroy(tubeMat); tubeMat = null; }
            if (scorchMat != null) { Destroy(scorchMat); scorchMat = null; }
            if (sootLightMat != null) { Destroy(sootLightMat); sootLightMat = null; }
            swapped = false;
        }
    }

    /// <summary>A wall's breach: for a few seconds its surface is the game's thin drywall, so
    /// bullets go through it; then the wall's own surface comes back.</summary>
    public class NuketownWallBreach : MonoBehaviour
    {
        public float Life = 3f;

        float t;
        SurfaceMaterial surface;
        SurfaceMaterialDef original, thin;
        bool restored;

        void Awake()
        {
            surface = GetComponent<SurfaceMaterial>();
            if (surface == null) surface = GetComponentInParent<SurfaceMaterial>();
            thin = NuketownPlugin.ThinSurface();
            if (surface == null || thin == null)
            {
                Destroy(this);
                return;
            }
            original = surface.Def;
            if (original == null || original == thin)
            {
                Destroy(this);
                return;
            }
            surface.Def = thin;
        }

        public void Extend()
        {
            t = 0f;
        }

        void Update()
        {
            t += Time.deltaTime;
            if (t >= Life) Restore();
        }

        void OnDestroy()
        {
            Restore();
        }

        void Restore()
        {
            if (restored) return;
            restored = true;
            if (surface != null && original != null) surface.Def = original;
        }
    }

}
