using System.Collections.Generic;

namespace GriefLogServerside.Logic
{
    /// <summary>
    /// Decides who most likely destroyed a piece. The destroy message comes from the piece's network owner,
    /// who isn't always the attacker, so anything not backed by a relayed hit is at most "likely".
    /// </summary>
    public static class CulpritResolver
    {
        /// <param name="relayedAttacker">Player seen hitting or removing this piece just before, or 0.</param>
        /// <param name="senderIsServer">The server itself sent the destroy message.</param>
        /// <param name="sender">Player whose client sent the destroy message, or 0.</param>
        /// <param name="nearby">Players close to the piece.</param>
        public static Confidence Resolve(long relayedAttacker, bool senderIsServer, long sender, IList<long> nearby, out long culprit)
        {
            culprit = relayedAttacker;
            if (relayedAttacker != 0) return Confidence.Confirmed;
            if (senderIsServer) return Confidence.Server;

            if (sender != 0 && nearby.Count == 1 && nearby[0] == sender)
            {
                culprit = sender;
                return Confidence.Likely;
            }
            return Confidence.Unclear;
        }
    }
}
