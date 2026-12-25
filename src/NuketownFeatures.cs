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
//   - the loose props break when shot or hit enough (NuketownBreakable; the object is destroyed).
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
using TubeKit;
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

        static GameShaderHold smokeShaderHold;
        static Material smokeMaterial;
        static Material fireMaterial;
        static Texture2D softPuff;

        static ExternalReference<VisualEffectDef> explosionVfx;
        static bool explosionVfxTried;

        /// <summary>The game's own sounds, from its content list, played through the game's sound
        /// system so its mixer and the player's sound settings apply. A build without one logs
        /// once and carries on.</summary>
        const string GlassShardSound = "{4d377670-589c-428d-b5ef-26816a052e6d}";       // event:/Sfx/Imp/Obj/imp_GlassShard
        const string VehicleExplosionSound = "{aa608190-ed64-45eb-8ecb-bf4e79c9f70c}"; // event:/Sfx/Explosive/Explosion/xpl_Barrel_Explosion_A
        static bool soundWarned;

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

            CountLattices = lattices;
            CountWindows = windows;
            CountVehicles = vehicles;
            CountProps = props;
            Mod.Log.Info("Nuketown features: " + lattices + " climbable lattice(s) (grab layer " +
                         InteractionTriggerLayer + " " + LayerMask.LayerToName(InteractionTriggerLayer) + "), " +
                         windows + " breakable window(s), " + vehicles + " vehicle(s) with " + parts + " parts (" +
                         leftWhole + " left whole: the truck and the school bus), " +
                         props + " loose prop(s) made physical (" + propBreaks + " breakable).");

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
                {
                    var inter = go.AddComponent<Interactable>();
                    inter.grabAllowed = true;

                    var throwable = go.AddComponent<Throwable>();
                    throwable.responsiveness = 1f;
                    throwable.throwVelocityMultiplier = 1f;
                    throwable.autoDropDistance = 1.5f;
                    throwable.canBeMelee = false;
                    throwable.distantGrabbable = false;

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
        void SpawnPropBurst(Vector3 pos, float scale)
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
                main.startColor = new Color(0.62f, 0.58f, 0.5f, 0.7f);
                main.maxParticles = 40;
                main.gravityModifier = 0.25f;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                var emission = ps.emission;
                emission.enabled = true;
                emission.rateOverTime = 0f;
                emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 16) });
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
        static void PlayGameSound(string id, Vector3 pos)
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

        static void Flash(Vector3 pos, float intensity, float life)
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
    }

    /// <summary>What a window or a vehicle part listens with: the game calls OnHit for bullets and
    /// BluntHit for melee, and after enough damage the OnBreak event runs.</summary>
    public class NuketownBreakable : MonoBehaviour, IGetHit, IGetBluntHit
    {
        public float Health = 1f;
        public float DamagePerHit = 50f;
        public bool Broken { get; private set; }
        public event Action OnBreak;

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
}
