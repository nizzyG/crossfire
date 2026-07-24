using System;
using Crossfire.Sim;
using UnityEngine;

namespace Crossfire.Unity.Runtime
{
    /// <summary>
    /// Converts presentation-frame time into fixed authoritative sim ticks.
    /// Unity time stays on this side of the sim boundary.
    /// </summary>
    public sealed class SimulationRunner : MonoBehaviour
    {
        private const int SimulationTicksPerSecond = 60;

        private readonly FixedStepSimulationLoop _simulation =
            new FixedStepSimulationLoop(SimulationTicksPerSecond);

        public long TickCount => _simulation.TickCount;

        private void Update()
        {
            _simulation.Advance(TimeSpan.FromSeconds(Time.unscaledDeltaTime));
        }
    }
}
