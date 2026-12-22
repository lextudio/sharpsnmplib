using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace Lextm.SharpSnmpLib.Security
{
    /// <summary>
    /// Tracks the clocks of remote engines to recognize replayed messages (RFC 3414 section 3.2, step 7b).
    /// </summary>
    internal sealed class EngineTimeWindow
    {
        private const int WindowInSeconds = 150;

        private readonly Dictionary<string, Clock> _clocks = new();
        private readonly Func<long> _now;

        public EngineTimeWindow()
            : this(() => Stopwatch.GetTimestamp() / Stopwatch.Frequency)
        {
        }

        internal EngineTimeWindow(Func<long> now)
        {
            _now = now;
        }

        /// <summary>
        /// Checks an authenticated message. Do not pass others, because the message can move the clock of its engine.
        /// </summary>
        public bool Accept(byte[] engineId, int boots, int time)
        {
            if (boots < 0 || boots == int.MaxValue || time < 0)
            {
                return false;
            }

            var key = BitConverter.ToString(engineId);
            lock (_clocks)
            {
                var now = _now();
                if (!_clocks.TryGetValue(key, out var clock)
                    || boots > clock.Boots
                    || (boots == clock.Boots && time > clock.Time))
                {
                    _clocks[key] = new Clock(boots, time, now);
                    return true;
                }

                return boots == clock.Boots && time >= clock.Time + (now - clock.ReceivedAt) - WindowInSeconds;
            }
        }

        private readonly struct Clock
        {
            public Clock(int boots, int time, long receivedAt)
            {
                Boots = boots;
                Time = time;
                ReceivedAt = receivedAt;
            }

            public int Boots { get; }

            public int Time { get; }

            public long ReceivedAt { get; }
        }
    }
}
