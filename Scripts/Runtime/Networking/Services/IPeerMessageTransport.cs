using System;

namespace PranaTactics.Networking
{
    public interface IPeerMessageTransport : IOnlineService
    {
        event Action<NetMessage> MessageReceived;

        bool IsHostPlayer(int playerId);
    }
}
