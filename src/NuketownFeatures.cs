// Nuketown features: the code half of the Nuketown level mod.
//
// Adds the interactive bits the original map had, by attaching the game's own systems to the
// level's objects right after TubeKit finishes building the level (LevelHandle.Built):
//   - the porch lattices can be grabbed with a hand and climbed (kinematic Rigidbody + Interactable
//     + Climbable, with a hover collider on the game's InteractionTrigger layer - the setup the
//     game's own Meatmas tree uses),
//   - windows and other glass break when shot (NuketownBreakable on the glass),
//   - vehicles take a few hits and then go up in a blast that hurts what is near (NuketownBreakable
//     with a shared pool per vehicle + our own explosion: a push, damage and a flash).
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
        internal static int CountLattices, CountWindows, CountVehicles;

        internal static ConfigEntry<bool> ClimbableLattices;
        internal static ConfigEntry<bool> BreakableWindows;
        internal static ConfigEntry<bool> ExplodingVehicles;
        internal static ConfigEntry<bool> ScreenSky;
        internal static ConfigEntry<float> WindowHealth;
        internal static ConfigEntry<float> VehicleHealth;
        internal static ConfigEntry<float> DamagePerHit;
        internal static ConfigEntry<float> ExplosionRadius;
        internal static ConfigEntry<float> ExplosionDamage;

        static ExternalReference<VisualEffectDef> explosionVfx;
        static bool explosionVfxTried;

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
                    "Vehicles explode after enough hits.");
                ScreenSky = Config.Bind("Features", "ScreenSky", true,
                    "The TV screens (the Screen material) draw the level's sky through the game's own " +
                    "FakeSkybox shader, as the game's fake windows do, and glitch when shot.");
                WindowHealth = Config.Bind("Features", "WindowHealth", 1f,
                    "Damage a window takes before it breaks (one bullet is 50 by default).");
                VehicleHealth = Config.Bind("Features", "VehicleHealth", 120f,
                    "Damage a vehicle takes before it explodes (one bullet is 50 by default).");
                DamagePerHit = Config.Bind("Features", "DamagePerHit", 50f,
                    "Damage one bullet or melee hit deals to windows and vehicles.");
                ExplosionRadius = Config.Bind("Features", "ExplosionRadius", 8f,
                    "Vehicle explosion radius in metres.");
                ExplosionDamage = Config.Bind("Features", "ExplosionDamage", 150f,
                    "Damage the vehicle explosion deals at its centre.");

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

            int lattices = 0, windows = 0, vehicles = 0, parts = 0;

            if (ExplodingVehicles.Value)
            {
                foreach (var group in Cluster(carObjects, 1.0f))
                {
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
                        b.OnBreak += () => ExplodeVehicle(at, pool);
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

            CountLattices = lattices;
            CountWindows = windows;
            CountVehicles = vehicles;
            Mod.Log.Info("Nuketown features: " + lattices + " climbable lattice(s) (grab layer " +
                         InteractionTriggerLayer + " " + LayerMask.LayerToName(InteractionTriggerLayer) + "), " +
                         windows + " breakable window(s), " + vehicles + " vehicle(s) with " + parts + " parts.");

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

        static bool IsWindow(string key)
        {
            return ContainsAny(key, WindowTokens);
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
                Flash(go.transform.position, 3f, 0.3f);
                UnityEngine.Object.Destroy(go);
            }
            catch (Exception e)
            {
                Mod.Log.Error("Nuketown window break: " + e);
            }
        }

        void ExplodeVehicle(Vector3 center, List<NuketownBreakable> parts)
        {
            try
            {
                Vector3 pos = center + Vector3.up * 0.8f;

                // push loose things and hurt everything breakable in reach (chains to other vehicles)
                var hits = Physics.OverlapSphere(pos, ExplosionRadius.Value);
                var pushed = new HashSet<Rigidbody>();
                foreach (var c in hits)
                {
                    if (c == null) continue;
                    var rb = c.attachedRigidbody;
                    if (rb != null && pushed.Add(rb))
                    {
                        float d = Vector3.Distance(pos, rb.worldCenterOfMass);
                        float t = Mathf.Clamp01(1f - d / ExplosionRadius.Value);
                        rb.AddExplosionForce(1500f * t + 250f, pos, ExplosionRadius.Value, 1.5f, ForceMode.Force);
                    }
                    var b = c.GetComponent<NuketownBreakable>();
                    if (b != null && !b.Broken)
                    {
                        float d = Vector3.Distance(pos, c.bounds.ClosestPoint(pos));
                        float dmg = ExplosionDamage.Value * Mathf.Clamp01(1f - d / ExplosionRadius.Value);
                        if (dmg > 0f) b.Hurt(dmg);
                    }
                }

                // the vehicle itself goes up
                foreach (var b in parts)
                    if (b != null && b.gameObject != null)
                        UnityEngine.Object.Destroy(b.gameObject);

                bool vfx = SpawnExplosionVfx(pos);
                if (!vfx) Flash(pos, 16f, 0.6f);
                else Flash(pos, 8f, 0.4f);
            }
            catch (Exception e)
            {
                Mod.Log.Error("Nuketown vehicle explosion: " + e);
            }
        }

        // the game's own explosion effect, when this build has one we can name
        bool SpawnExplosionVfx(Vector3 pos)
        {
            if (!explosionVfxTried)
            {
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
                            Mod.Log.Info("Nuketown: explosion effect " + url);
                            break;
                        }
                    }
                    catch (Exception e)
                    {
                        Mod.Log.Warning("Nuketown: " + url + " -> " + e.Message);
                    }
                }
            }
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
                Mod.Log.Warning("Nuketown: explosion effect failed: " + e.Message);
            }
            return false;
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
