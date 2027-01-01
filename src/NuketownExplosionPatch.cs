// The game's own explosions, patched: when one goes off, the walls around it take shrapnel
// holes, burn marks and smoke. This is the only file that knows the game's explosion classes;
// a game update that moves them turns the feature off with one warning, and nothing else of the
// mod changes (see TubeKit's docs, recipes/game-patch.md).
using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace Gratta.NuketownFeatures
{
    internal static class NuketownExplosionPatch
    {
        const string FragType = "Footlong.FragExplosion";
        const string ForceType = "Footlong.ForceExplosion";

        /// <summary>Called by TubeKit's TryPatch. Throws when the game is not as the mod knows it.</summary>
        internal static void Apply(Harmony harmony)
        {
            Patch(harmony, FragType);
            Patch(harmony, ForceType);
        }

        static void Patch(Harmony harmony, string typeName)
        {
            Type type = AccessTools.TypeByName(typeName);
            if (type == null)
                throw new MissingMemberException(typeName + " is not in this game build");
            MethodInfo target = AccessTools.DeclaredMethod(type, "Explode", Type.EmptyTypes);
            if (target == null || target.ReturnType != typeof(void))
                throw new MissingMethodException(typeName, "Explode");
            harmony.Patch(target, postfix: new HarmonyMethod(typeof(NuketownExplosionPatch), nameof(Postfix)));
        }

        static void Postfix(object __instance)
        {
            try
            {
                var component = __instance as Component;
                if (component == null) return;
                NuketownPlugin.BlastWalls(component.transform.position, 8f);
            }
            catch (Exception e)
            {
                NuketownPlugin.Mod.Log.WarningOnce("explosion walls",
                    "Nuketown walls: an explosion could not mark the walls: " + e.Message);
            }
        }
    }
}
