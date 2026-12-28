using System.Collections.Generic;

namespace GriefLogServerside.Server
{
    /// <summary>
    /// Finds the player ID behind a connection. Unmodded clients never send the "PlayerID" message, so
    /// peer.m_playerID stays 0 for them. The character object always has the ID, the same one pieces store as creator.
    /// </summary>
    internal static class PeerIdentity
    {
        // Remembered per connection, because the character object is gone while the player is dead.
        private static readonly Dictionary<long, long> Known = new Dictionary<long, long>();

        internal static long PlayerId(ZNetPeer peer)
        {
            if (!peer.m_characterID.IsNone())
            {
                ZDO character = ZDOMan.instance.GetZDO(peer.m_characterID);
                long id = character != null ? character.GetLong(ZDOVars.s_playerID, 0L) : 0L;
                if (id != 0L)
                {
                    Known[peer.m_uid] = id;
                    return id;
                }
            }
            return Known.TryGetValue(peer.m_uid, out long known) ? known : peer.m_playerID;
        }

        internal static void Forget(long uid) => Known.Remove(uid);

        internal static void Reset() => Known.Clear();
    }
}
