using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace LmpClient.ModuleStore.Patching
{
    /// <summary>
    /// This class intention is to patch part modules methods so if they modify a field that is persistent it triggers an event
    /// </summary>
    public class PartModuleRunner
    {
        public static bool Ready => _awakeTask.IsCompleted;
        private static Task _awakeTask;
        private static double _percentage;


        /// <summary>
        /// Call this method to scan all the PartModules and patch the methods
        /// </summary>
        public static void Awake()
        {
            if (_awakeTask != null) return;

            // FORK: lmp-cs18 (6) -- patch on the calling (main) thread, one module at a time (lmp-F14: Rosetta crashes)
            // (see the Fork Change Notes at the end of this file)
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var partModules = AppDomain.CurrentDomain.GetAssemblies().SelectMany(a => a.GetTypes()
                .Where(myType => myType.IsClass && myType.IsSubclassOf(typeof(PartModule))))
                .ToArray();

            foreach (var partModule in partModules)
            {
                try
                {
                    PartModulePatcher.PatchFieldsAndMethods(partModule);
                    IncreasePercentage(1d / partModules.Length);
                }
                catch (Exception ex)
                {
                    LunaLog.LogError($"Exception patching module {partModule.Name} from assembly {partModule.Assembly.GetName().Name}: {ex.Message}");
                }
            }

            _awakeTask = Task.FromResult(true);
            LunaLog.Log($"[LMP]: Patched {partModules.Length} part modules on the main thread in {watch.ElapsedMilliseconds} ms (lmp-F14)");
        }

        /// <summary>
        /// Reads the percentage in a thread safe manner
        /// </summary>
        /// <returns></returns>
        public static string GetPercentage()
        {
            return (Interlocked.CompareExchange(ref _percentage, 0, 0) * 100).ToString("0.##");
        }

        /// <summary>
        /// Increases the percentage in a thread safe manner
        /// </summary>
        private static double IncreasePercentage(double value)
        {
            var newCurrentValue = _percentage; // non-volatile read, so may be stale
            while (true)
            {
                var currentValue = newCurrentValue;
                var newValue = currentValue + value;
                newCurrentValue = Interlocked.CompareExchange(ref _percentage, newValue, currentValue);

                // ReSharper disable once CompareOfFloatsByEqualityOperator
                if (newCurrentValue == currentValue)
                    return newValue;
            }
        }
    }
}
//=====================================================================================\
// Fork Change Notes (oldest first; add new entries at the end)
//   Fork: mrchriswanderson/LunaMultiplayer, from LunaMultiplayer/LunaMultiplayer
//   master 8550d29a. Each change is marked in the code with a "FORK: lmp-csNN (n)"
//   comment; what it does, why, and how it was tested are here. Each change set's
//   full write-up is in CustomCodeDoc/change-sets/lmp-csNN-<slug>.md.
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-06 - lmp-cs18 (6): the part modules patched on the main thread, in turn.
//   Write-up: CustomCodeDoc/change-sets/lmp-cs18-own-master-server.md; the finding,
//   lmp-F14, in CustomCodeDoc/review/game-log-findings.md
//   Upstream ran PartModulePatcher in a Task.Run with Parallel.ForEach: Harmony wrote
//   method detours on worker threads while Unity's main thread JIT-compiled. On the
//   Macs (KSP runs under Rosetta) starts crashed in Mono's code generator with a
//   worker thread inside Harmony.Patch -> DetourMethod (Player1: 2 crashes in 2
//   starts on the first lmp-cs18 Mac build). Now done in Awake on the main thread;
//   the time taken is logged ("Patched N part modules ... in N ms") to weigh the cost.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
