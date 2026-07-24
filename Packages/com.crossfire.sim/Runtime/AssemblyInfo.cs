#nullable enable

using System.Runtime.CompilerServices;

// The fixed-point backbone — 128-bit intermediates, the generated trig table —
// is internal because nothing outside the module should reach for it, and
// tested directly because it is what every other operation's correctness rests
// on. Unity's test assembly and the headless one share this name.
[assembly: InternalsVisibleTo("Crossfire.Sim.Tests")]
