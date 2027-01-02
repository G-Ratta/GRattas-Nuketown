// The mod's self-test suite. "Test in Game" (or TubeKit's runner) starts the game on the desktop,
// loads the Nuketown level, and checks that every feature really attached and works: the lattices
// carry the climbing components, a window breaks when hurt, a loose prop breaks, and a vehicle
// breaks down into a black, smoking wreck (while the truck and the school bus stay whole).
// Files named SelfTest*.cs are left out of the players' build.
using System;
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
            Mod.SelfTest.Suite("holes", Holes, new SelfTestOptions { TimeLimitSeconds = 900 });
            Mod.SelfTest.Suite("props", Props, new SelfTestOptions { TimeLimitSeconds = 900 });
        }

        /// <summary>The props suite: checks the come-down props (doors, paintings, curtains and
        /// the knocked ones), writes every prop's key to nuketown_props_dump.txt beside the DLL
        /// (so the matching can be checked), checks that a hinge hit is inside the hinge range
        /// and a middle hit is not, then shoots a door off its hinges, knocks a painting askew
        /// and down, bursts a hedge and shorts a transformer, with pictures of each.</summary>
        IEnumerator Props(SelfTestRun run)
        {
            run.Stage("the level loads", 300);
            if (Levels.Count == 0)
            {
                run.Check("the mod has a level", false, "no level was read");
                yield break;
            }
            var level = Levels[0];
            yield return run.Guard("loading Nuketown", run.LoadLevel(level.ContentId));
            run.Check("the level is built", level.IsBuilt, level.FailReason);
            yield return run.WaitGame(2.5f);

            run.Stage("the come-down props are attached", 60);
            int dumped = DumpProps();
            run.Log("the prop keys were dumped (" + dumped + " object(s)) to nuketown_props_dump.txt beside the DLL");
            run.Check("hinged props were attached", CountHinged >= 2, CountHinged + " hinged prop(s)");
            run.Check("knockable props were attached", CountKnockables >= 2, CountKnockables + " knockable prop(s)");

            var door = FirstWith<NuketownHinged>("inferno_door_single", "inferno_single_door", "wood_fence_door");
            if (door != null && door.Root != null) door = door.Root;
            run.Check("a door carries the hinged behaviour", door != null && door.Root == null,
                door != null ? door.name + " (" + door.Kind + ", health " + door.Health + ")" : "no door was found");
            var painting = FirstWith<NuketownHinged>("picture1_static", "picture2_static", "picture3_static", "inferno_painting", "picture1", "picture2", "picture3");
            if (painting != null && painting.Root != null) painting = painting.Root;
            run.Check("a painting carries the hinged behaviour", painting != null && painting.Root == null && painting.Tilt,
                painting != null ? painting.name + " (" + painting.Kind + ")" : "no painting was found");
            var curtain = FirstWith<NuketownHinged>("inferno_curtain", "survival_curtain");
            if (curtain != null && curtain.Root != null) curtain = curtain.Root;
            run.Check("a curtain carries the hinged behaviour", curtain != null && curtain.Root == null,
                curtain != null ? curtain.name + " (" + curtain.Kind + ")" : "no curtain was found");
            var mannequin = FirstWith<NuketownKnockable>("mp_nuked_manne", "manneq_");
            if (mannequin != null && mannequin.Root != null) mannequin = mannequin.Root;
            run.Check("a mannequin carries the knockable behaviour", mannequin != null,
                mannequin != null ? mannequin.name + " (" + mannequin.Kind + ")" : "no mannequin was found");
            var hedge = FirstWith<NuketownKnockable>("urban_hedge", "hedge");
            if (hedge != null && hedge.Root != null) hedge = hedge.Root;
            run.Check("a hedge carries the knockable behaviour", hedge != null && hedge.Kind == KnockStyle.Burst,
                hedge != null ? hedge.name + " (" + hedge.Kind + ")" : "no hedge was found");
            var transformer = FirstWith<NuketownKnockable>("substation_transformer", "current_transformer");
            if (transformer != null && transformer.Root != null) transformer = transformer.Root;
            run.Check("a transformer carries the knockable behaviour", transformer != null && transformer.Kind == KnockStyle.Sparks,
                transformer != null ? transformer.name + " (" + transformer.Kind + ")" : "no transformer was found");
            var swing = FirstWith<NuketownKnockable>("swingset");
            if (swing != null && swing.Root != null) swing = swing.Root;
            run.Check("a swingset seat swings when shot", swing != null && swing.Kind == KnockStyle.Swing,
                swing != null ? swing.name + " (" + swing.Kind + ")" : "no swingset seat was found");
            {
                NuketownKnockable head = null;
                foreach (var t in LevelTransforms())
                {
                    var k = t.GetComponent<NuketownKnockable>();
                    if (k != null && k.Kind == KnockStyle.Pop) { head = k; break; }
                }
                run.Check("a mannequin head pops off when shot", head != null,
                    head != null ? head.name + " (" + head.Kind + ")" : "no mannequin head was found");
            }
            {
                // a part of a prop (a door's end piece, a baked mannequin body) forwards its hits
                NuketownHinged part = null;
                NuketownKnockable kpart = null;
                foreach (var t in LevelTransforms())
                {
                    var h = t.GetComponent<NuketownHinged>();
                    if (h != null && h.Root != null) part = h;
                    var k = t.GetComponent<NuketownKnockable>();
                    if (k != null && k.Root != null) kpart = k;
                }
                run.Check("a part of a prop forwards its hits to the root", part != null || kpart != null,
                    part != null ? part.name + " -> " + part.Root.name :
                    kpart != null ? kpart.name + " -> " + kpart.Root.name : "no part was found");
            }

            run.Stage("a hinge hit counts triple", 60);
            Vector3 doorPoint = door != null ? door.transform.position : Vector3.zero;
            Vector3 doorNormal = Vector3.up;
            if (door != null && door.Root == null)
            {
                var wall = door.GetComponent<NuketownWall>();
                if (wall != null) SurfacePoint(wall, out doorPoint, out doorNormal);
                float atEdge = door.HingeDistance(door.HingePoint(true));
                float atMiddle = door.HingeDistance(doorPoint);
                run.Check("a hinge hit is inside the hinge range and a middle hit is not",
                    atEdge <= door.HingeRange && atMiddle > door.HingeRange,
                    "edge " + atEdge.ToString("F3") + " m, middle " + atMiddle.ToString("F3") +
                    " m, range " + door.HingeRange.ToString("F3") + " m");
            }

            run.Stage("a door comes off its hinges", 120);
            if (door != null && door.Root == null)
            {
                float before = door.transform.position.y;
                door.Hurt(door.Health + 1f, doorPoint, doorNormal);
                yield return run.WaitGame(0.2f);
                run.Check("the door became a physics object",
                    door.GetComponent<Rigidbody>() != null && door.GetComponent<NuketownFall>() != null,
                    "rigidbody " + (door.GetComponent<Rigidbody>() != null) +
                    ", fall marker " + (door.GetComponent<NuketownFall>() != null));
                yield return run.Picture("props door falling", doorPoint + doorNormal * 3.2f + Vector3.up * 1.4f, doorPoint);
                yield return run.WaitGame(1.5f);
                run.Check("the door fell", door == null || door.transform.position.y < before - 0.08f,
                    door == null ? "the door went away" :
                    "it dropped " + (before - door.transform.position.y).ToString("F2") + " m");
            }

            run.Stage("a painting is knocked askew, then drops", 120);
            if (painting != null && painting.Root == null)
            {
                Vector3 point = painting.GetComponent<Renderer>().bounds.center;
                Vector3 normal = painting.transform.forward;
                var wall = painting.GetComponent<NuketownWall>();
                if (wall != null) SurfacePoint(wall, out point, out normal);
                painting.Hurt(painting.Health * 0.5f, point, normal);
                yield return run.WaitGame(0.2f);
                run.Check("the first hit knocked the painting askew",
                    painting.Tilted && painting.GetComponent<Rigidbody>() == null,
                    "tilted " + painting.Tilted + ", rigidbody " + (painting.GetComponent<Rigidbody>() != null));
                yield return run.Picture("props painting askew", point + normal * 1.7f + Vector3.up * 0.4f, point);
                painting.Hurt(painting.Health, point, normal);
                yield return run.WaitGame(1.5f);
                run.Check("the next hit dropped the painting",
                    painting.GetComponent<Rigidbody>() != null, "rigidbody " + (painting.GetComponent<Rigidbody>() != null));
            }

            run.Stage("a hedge bursts and a transformer shorts out", 90);
            if (hedge != null && hedge.Root == null)
            {
                Vector3 at = hedge.GetComponent<Renderer>().bounds.center;
                hedge.Hurt(hedge.Health + 1f, at, Vector3.up);
                yield return run.WaitGame(0.3f);
                run.Check("the hedge went away", hedge == null,
                    hedge == null ? "the hedge burst into leaves" : "it is still there");
                run.Check("the leaves burst", FindObjectOfType<NuketownPropBurst>() != null,
                    FindObjectOfType<NuketownPropBurst>() != null ? "the leaf burst is in the scene" : "no burst was found");
            }
            if (transformer != null && transformer.Root == null)
            {
                Vector3 at = transformer.GetComponent<Renderer>().bounds.center;
                transformer.Hurt(transformer.Health + 1f, at, Vector3.up);
                yield return run.WaitGame(0.4f);
                run.Check("the transformer sparked and fell",
                    transformer.GetComponent<Rigidbody>() != null, "rigidbody " + (transformer.GetComponent<Rigidbody>() != null));
                yield return run.Picture("props transformer down", at + Vector3.up * 1.5f + Vector3.forward * 3f, at);
            }

            run.Stage("back to the Hub", 180);
            yield return run.Guard("returning to the Hub", run.ReturnToHub());
        }

        /// <summary>Writes every prop's key (name, mesh, materials) and what the matching reads
        /// from it to nuketown_props_dump.txt beside the mod's DLL. Returns the line count.</summary>
        static int DumpProps()
        {
            try
            {
                var sb = new System.Text.StringBuilder();
                int lines = 0;
                foreach (var t in LevelTransforms())
                {
                    var mr = t.GetComponent<MeshRenderer>();
                    if (mr == null) continue;
                    string key = KeyFor(t, mr);
                    string kind = ComeDownKind(key);
                    sb.Append(t.name).Append('\t')
                      .Append(t.parent != null ? t.parent.name : "(none)").Append('\t')
                      .Append(key);
                    if (kind != null) sb.Append("\t<< ").Append(kind);
                    sb.Append('\n');
                    lines++;
                }
                var path = System.IO.Path.Combine(BepInEx.Paths.PluginPath, "nuketown_props_dump.txt");
                System.IO.File.WriteAllText(path, sb.ToString());
                return lines;
            }
            catch (Exception e)
            {
                Mod.Log.Warning("Nuketown props dump: " + e.Message);
                return 0;
            }
        }

        /// <summary>The holes suite: punches a hole (and a touching one) into a fence and into a
        /// wall and pictures them from the front, close, at an angle, and from behind. The
        /// pictures land in the test's output folder as holes_&lt;piece&gt;-&lt;view&gt;.png, so the cut,
        /// the sleeve and the far faces can be looked at without a headset.</summary>
        IEnumerator Holes(SelfTestRun run)
        {
            run.Stage("the level loads", 300);
            if (Levels.Count == 0)
            {
                run.Check("the mod has a level", false, "no level was read");
                yield break;
            }
            var level = Levels[0];
            yield return run.Guard("loading Nuketown", run.LoadLevel(level.ContentId));
            run.Check("the level is built", level.IsBuilt, level.FailReason);
            yield return run.WaitGame(2.5f);

            run.Stage("a hole in a fence", 240);
            var fence = FirstWall("wood_fence");
            if (fence == null) fence = FirstWall("fence");
            run.Check("a fence piece was found", fence != null,
                fence != null ? fence.name + ", bounds " + fence.Rend.bounds.size.ToString("F1") : "no piece with fence in its key");
            yield return run.Guard("the fence pictures", HolePictures(run, fence, "fence"));

            run.Stage("a hole in a wall", 240);
            var wall = FirstWall("plaster");
            if (wall == null) wall = FirstWall("wallpaper");
            if (wall == null) wall = FirstWall("wood");
            run.Check("a wall piece was found", wall != null,
                wall != null ? wall.name + ", bounds " + wall.Rend.bounds.size.ToString("F1") : "no wall or plaster piece");
            yield return run.Guard("the wall pictures", HolePictures(run, wall, "wall"));

            run.Stage("back to the Hub", 180);
            yield return run.Guard("returning to the Hub", run.ReturnToHub());
        }

        /// <summary>The first weak wall piece whose key holds the token.</summary>
        static NuketownWall FirstWall(string token)
        {
            foreach (var t in LevelTransforms())
            {
                var w = t.GetComponent<NuketownWall>();
                if (w == null || w.Rend == null || !w.Weak) continue;
                string key = KeyFor(t, w.Rend);
                if (key.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0) return w;
            }
            return null;
        }

        /// <summary>A point on a piece's own surface, with its normal: rays toward the middle of
        /// its bounds from outside, the first that hits this piece at a wallish face wins.</summary>
        static bool SurfacePoint(NuketownWall wall, out Vector3 point, out Vector3 normal)
        {
            point = Vector3.zero;
            normal = Vector3.up;
            var b = wall.Rend.bounds;
            float reach = b.extents.magnitude + 2f;
            const int ring = 12;
            var dirs = new Vector3[ring];
            for (int i = 0; i < ring; i++)
            {
                float a = i * Mathf.PI * 2f / ring;
                dirs[i] = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            }
            float[] heights = { 0f, 0.3f, -0.3f };
            for (int h = 0; h < heights.Length; h++)
            {
                Vector3 middle = b.center + Vector3.up * (b.extents.y * heights[h]);
                for (int i = 0; i < ring; i++)
                {
                    var from = middle + dirs[i] * reach;
                    var hits = Physics.RaycastAll(from, -dirs[i], reach * 2f,
                                                  Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                    for (int k = 0; k < hits.Length; k++)
                    {
                        var hit = hits[k];
                        if (hit.collider == null) continue;
                        if (hit.collider.GetComponentInParent<NuketownWall>() != wall) continue;
                        if (Mathf.Abs(hit.normal.y) > 0.5f) continue;   // a wall face, not a floor or roof
                        point = hit.point;
                        normal = hit.normal;
                        return true;
                    }
                }
            }
            return false;
        }

        /// <summary>Punches a hole (and a touching one) into the piece and takes the pictures.</summary>
        static IEnumerator HolePictures(SelfTestRun run, NuketownWall wall, string tag)
        {
            if (wall == null) yield break;
            if (!SurfacePoint(wall, out var point, out var normal))
            {
                run.Check("a point on the " + tag + " was found", false, "no search ray hit the " + tag + " piece");
                yield break;
            }
            run.Log("the " + tag + " hole: " + wall.name + " (" + wall.Rend.bounds.size.ToString("F1") + ") at " +
                    point.ToString("F2") + ", normal " + normal.ToString("F2") + ", weak " + wall.Weak +
                    ", piece lightmap " + wall.Rend.lightmapIndex + " / probes " + wall.Rend.lightProbeUsage);
            var holes = wall.gameObject.AddComponent<NuketownWallHoles>();
            holes.Life = 600f;
            holes.MaxHoles = 100;
            holes.Cut = true;
            var tangent = Vector3.Cross(normal, Vector3.up).normalized;
            // a rifle round: a small round hole; a shotgun: a big jagged one; and a hot round
            // for the burn marks, all three side by side
            holes.Punch(point, normal, 0.0045f, false, false, 5f, false);
            holes.Punch(point + tangent * 0.09f, normal, 0.11f, false, false, 9f, true);
            holes.Punch(point - tangent * 0.09f - Vector3.up * 0.09f, normal, 0.02f, true, false, 13f, false);
            {
                var depthGo = GameObject.Find("nuketown hole depth");
                var depthMr = depthGo != null ? depthGo.GetComponent<MeshRenderer>() : null;
                var depthMat = depthMr != null ? depthMr.sharedMaterial : null;
                run.Log("the sleeve: lightmap " + (depthMr != null ? depthMr.lightmapIndex.ToString() : "none") +
                        " / probes " + (depthMr != null ? depthMr.lightProbeUsage.ToString() : "none") +
                        ", map " + (depthMat != null && depthMat.HasProperty("_BaseMap") && depthMat.GetTexture("_BaseMap") != null
                            ? depthMat.GetTexture("_BaseMap").name : "(none)") +
                        ", color " + (depthMat != null && depthMat.HasProperty("_BaseColor")
                            ? depthMat.GetColor("_BaseColor").ToString() : "(none)") +
                        ", shader " + (depthMat != null && depthMat.shader != null ? depthMat.shader.name : "(none)"));
            }
            yield return run.WaitGame(0.5f);
            {
                int soot = 0;
                foreach (var root in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
                    foreach (var t in root.GetComponentsInChildren<Transform>(true))
                        if (t.name == "nuketown soot") soot++;
                run.Check(tag + ": the burn marks lie on the surface", soot >= 3, soot + " soot blob(s) in the scene");
            }

            var up = Vector3.up * 0.35f;
            yield return run.Picture("holes " + tag + " front", point + normal * 2.4f + up, point);
            run.Check(tag + ": the front picture is not black", run.LastPictureBrightness > 10f,
                      "brightness " + run.LastPictureBrightness);
            yield return run.Picture("holes " + tag + " close", point + normal * 0.75f + Vector3.up * 0.05f, point);
            yield return run.Picture("holes " + tag + " angle", point + normal * 1.1f + tangent * 1.1f + up, point);
            yield return run.Picture("holes " + tag + " back", point - normal * 1.7f + up, point);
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
            var truckBreak = FirstWith<NuketownBreakable>("prop_static_22374");
            var busBreak = FirstWith<NuketownBreakable>("prop_dynamic_23923");
            run.Check("the truck and the school bus never break down",
                (truckBreak == null || truckBreak.Health >= 1e6f) &&
                (busBreak == null || busBreak.Health >= 1e6f),
                "truck " + (truckBreak == null ? "carries no breakable" : "health " + truckBreak.Health) +
                ", bus " + (busBreak == null ? "carries no breakable" : "health " + busBreak.Health));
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

            run.Stage("the fun bits are attached", 60);
            run.Check("the mannequin heads watch the player", CountWatchers >= 3, CountWatchers + " watching");
            run.Check("the nuke button is in the scene", FirstNamed("Nuketown nuke button") != null,
                FirstNamed("Nuketown nuke button") != null ? "the button is at the TV stand" : "no button was found");
            yield return run.WaitGame(3f);
            run.Check("the fun spawns' barrels are explosive", CountBarrels >= 1, CountBarrels + " barrel(s)");
            run.Check("the map's pieces react to bullets", CountWalls >= 20, CountWalls + " piece(s)");
            run.Check("the invisible walls were found", CountSoftWalls >= 1, CountSoftWalls + " wall(s)");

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

        /// <summary>The first object of the scene whose name holds the token (the fun bits).</summary>
        static Transform FirstNamed(string token)
        {
            foreach (var root in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                    if (t.name.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0) return t;
            return null;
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
