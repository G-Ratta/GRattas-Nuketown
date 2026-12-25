// The mod's self-test suite. "Test in Game" (or TubeKit's runner) starts the game on the desktop,
// loads the Nuketown level, and checks that every feature really attached and works: the lattices
// carry the climbing components, a window breaks when hurt, a loose prop breaks, and a vehicle
// breaks down into a black, smoking wreck (while the truck and the school bus stay whole).
// Files named SelfTest*.cs are left out of the players' build.
using System.Collections;
using Footlong;
using TubeKit;
using UnityEngine;

namespace Gratta.NuketownFeatures
{
    public partial class NuketownPlugin
    {
        void AddSelfTests()
        {
            Mod.SelfTest.Suite("main", Main, new SelfTestOptions { TimeLimitSeconds = 600 });
        }

        IEnumerator Main(SelfTestRun run)
        {
            run.Stage("the level loads", 240);
            if (Levels.Count == 0)
            {
                run.Check("the mod has a level", false, "no level was read");
                yield break;
            }
            var level = Levels[0];
            yield return run.Guard("loading Nuketown", run.LoadLevel(level.ContentId));
            run.Check("the level is built", level.IsBuilt, level.FailReason);
            yield return run.WaitGame(2.5f);

            run.Stage("the features are attached", 60);
            run.Check("climbable lattices were attached", CountLattices >= 2, CountLattices + " attached");
            run.Check("breakable windows were attached", CountWindows >= 30, CountWindows + " attached");
            run.Check("breakable vehicles were attached", CountVehicles >= 4, CountVehicles + " attached");
            run.Check("loose props were made physical", CountProps >= 20, CountProps + " attached");
            {
                string detail;
                run.Check("the screens can draw the level's sky", ScreenSkyOk(out detail), detail);
            }
            var lattice = FirstWith<Climbable>("lattice");
            run.Check("a lattice can be grabbed", lattice != null,
                lattice != null ? "a lattice carries Climbable" : "no lattice carries Climbable");
            if (lattice != null)
            {
                var rb = lattice.GetComponent<Rigidbody>();
                var inter = lattice.GetComponent<Interactable>();
                Collider grabCollider = null;
                foreach (var c in lattice.GetComponentsInChildren<Collider>())
                    if (c.gameObject.name == "grab collider")
                        grabCollider = c;
                run.Check("the lattice carries the hand's grab setup",
                    rb != null && rb.isKinematic && inter != null && grabCollider != null,
                    "rigidbody=" + (rb != null) + ", kinematic=" + (rb != null && rb.isKinematic) +
                    ", interactable=" + (inter != null) + ", grab collider=" + (grabCollider != null));
                var hand = FindObjectOfType<InteractionHand>();
                bool hoverOk = hand == null || (grabCollider != null && (hand.HoverMask.value & (1 << grabCollider.gameObject.layer)) != 0);
                run.Check("the hand's hover looks at the lattice's grab collider",
                    grabCollider != null && hoverOk,
                    hand == null ? "no hands on the desktop to check" :
                    (grabCollider == null ? "no grab collider" :
                     "collider on layer " + grabCollider.gameObject.layer + " (" + LayerMask.LayerToName(grabCollider.gameObject.layer) +
                     "), hoverMask=0x" + hand.HoverMask.value.ToString("x8")));
            }
            run.Check("a window can break", FirstWith<NuketownBreakable>("window_uban", "glass01") != null,
                FirstWith<NuketownBreakable>("window_uban", "glass01") != null
                    ? "a window carries NuketownBreakable"
                    : "no window carries NuketownBreakable");
            run.Check("a vehicle can break down", FirstWith<NuketownBreakable>("m35", "police", "dust_300d") != null,
                FirstWith<NuketownBreakable>("m35", "police", "dust_300d") != null
                    ? "a vehicle carries NuketownBreakable"
                    : "no vehicle carries NuketownBreakable");
            run.Check("the truck and the school bus cannot break down",
                FirstWith<NuketownBreakable>("prop_static_22374") == null &&
                FirstWith<NuketownBreakable>("prop_dynamic_23923") == null,
                "the truck and the school bus carry no NuketownBreakable");
            var prop = FirstWith<Rigidbody>("cardboard_boxes", "patio_chair", "misc_pan-2", "interiors_books");
            run.Check("a loose prop can be grabbed", prop != null &&
                prop.GetComponent<Interactable>() != null && prop.GetComponent<Throwable>() != null,
                prop == null ? "no loose prop carries a Rigidbody" :
                "rigidbody=" + (prop.GetComponent<Rigidbody>() != null) +
                ", interactable=" + (prop.GetComponent<Interactable>() != null) +
                ", throwable=" + (prop.GetComponent<Throwable>() != null));
            run.Check("a loose prop can break",
                FirstWith<NuketownBreakable>("cardboard_boxes", "patio_chair", "misc_pan-2", "interiors_books") != null,
                FirstWith<NuketownBreakable>("cardboard_boxes", "patio_chair", "misc_pan-2", "interiors_books") != null
                    ? "a loose prop carries NuketownBreakable"
                    : "no loose prop carries NuketownBreakable");

            run.Stage("breaking a window", 60);
            var window = FirstWith<NuketownBreakable>("window_uban", "glass01");
            if (window != null)
            {
                window.Hurt(1000000f);
                yield return run.WaitGame(0.3f);
                run.Check("the window went away when broken", window == null,
                    window == null ? "the window was destroyed" : "it is still there");
            }

            run.Stage("breaking a prop", 60);
            var propBreak = FirstWith<NuketownBreakable>("cardboard_boxes", "patio_chair", "misc_pan-2", "interiors_books");
            if (propBreak != null)
            {
                propBreak.Hurt(1000000f);
                yield return run.WaitGame(0.3f);
                run.Check("the prop went away when broken", propBreak == null,
                    propBreak == null ? "the prop was destroyed" : "it is still there");
                var propBurst = FindObjectOfType<NuketownPropBurst>();
                run.Check("the prop burst into dust", propBurst != null,
                    propBurst != null ? "the dust burst is in the scene" : "no dust burst was found");
            }

            run.Stage("breaking a vehicle down", 60);
            var vehicle = FirstWith<NuketownBreakable>("m35", "police", "dust_300d");
            if (vehicle != null)
            {
                vehicle.Hurt(1000000f);
                yield return run.WaitGame(1f);
                bool wreck = vehicle != null && vehicle.GetComponent<NuketownWreck>() != null;
                run.Check("the vehicle stayed as a wreck", wreck,
                    wreck ? "the vehicle is still there, marked as a wreck" : "the vehicle went away");
                var smoke = FindObjectOfType<NuketownSmoke>();
                run.Check("the wreck smokes", smoke != null,
                    smoke != null ? "a smoke plume stands at the wreck" : "no smoke plume was found");
                var burst = FindObjectOfType<NuketownBurst>();
                run.Check("the wreck exploded with particles", burst != null,
                    burst != null ? "the explosion burst is in the scene" : "no explosion burst was found");
            }

            run.Stage("back to the Hub", 180);
            yield return run.Guard("returning to the Hub", run.ReturnToHub());
            run.Check("the level is unloaded", !level.IsCurrent);
        }

        /// <summary>The first level object whose name, mesh or materials hold one of the keys and
        /// that carries T (the same matching the features themselves use).</summary>
        static T FirstWith<T>(params string[] keys) where T : Component
        {
            foreach (var t in LevelTransforms())
            {
                string key = KeyFor(t, t.GetComponent<MeshRenderer>());
                bool match = false;
                foreach (var k in keys)
                    if (key.Contains(k))
                    {
                        match = true;
                        break;
                    }
                if (!match) continue;
                var c = t.GetComponent<T>();
                if (c != null) return c;
            }
            return null;
        }
    }
}
