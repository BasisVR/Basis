using Unity.Scripting.LifecycleManagement;
using Basis.BasisUI;
using System;
using System.Collections.Generic;

namespace Basis.BTween
{
    [NoAutoStaticsCleanup]
    public static class BasisTweenManager
    {
        private const int MAX_GROUP_COUNT = 16;
        private static readonly List<Action<double>> _tweenProcessors = new(MAX_GROUP_COUNT);

        /// <summary>What a tween moves on by in one frame at most, so that it is seen after a long frame and not over already.</summary>
        internal const double LongestStep = 1.0 / 30.0;
        private static double _lastRealTime;

        /// <summary>The time tweens run on, in seconds. It stands still while there is no menu.</summary>
        internal static double Now { get; private set; }

        internal static void RegisterGroup(Action<double> processor)
        {
            if (processor == null)
            {
                return;
            }

            if (_tweenProcessors.Contains(processor))
            {
                return;
            }

            _tweenProcessors.Add(processor);
        }

        public static void Simulate(double realtimeSinceStartupAsDouble)
        {
            if (BasisPanelGhost.Any)
            {
                BasisPanelGhost.Tick(realtimeSinceStartupAsDouble);
            }
            if (BasisMainMenu.Instance != null)
            {
                Now += Math.Clamp(realtimeSinceStartupAsDouble - _lastRealTime, 0.0, LongestStep);
                _lastRealTime = realtimeSinceStartupAsDouble;
                List<Action<double>> processors = _tweenProcessors;
                for (int Index = 0; Index < processors.Count; Index++)
                {
                    processors[Index](Now);
                }
            }
        }
    }
}
