using System.Collections.Generic;
using Game.Protocol;

namespace Game.Net
{
    public sealed class ChatHostConfig
    {
        public bool Enabled = true;
        public int MaxBytes = 200;
        public int MaxRunes = 120;
        public float Burst = 3f;
        public float RefillPerS = 0.5f;
        public int MinIntervalMs = 500;
        public float LocalRadiusM = 40f;
        public int QueuePerClient = 32;
        public int BytesPerTick = 512;
        public int TickHz = 60;
        public int DuplicateWindowS = 5;
        public int RateLimitedNotifyS = 3;
    }

    public struct ChatHostStats
    {
        public ulong MessagesAll, MessagesLocal, MessagesWhisper;
        public ulong RejectedRate, RejectedMalformed, RejectedDisabled, RejectedEmpty, RejectedTarget;
        public ulong BytesOut, QueueDropped;
    }

    public sealed class ChatHost
    {
        const int MaxClients = 64;

        struct Pos { public float X, Y, Z; public bool Ok; }

        sealed class Player
        {
            public bool Used, Ready, HasRefill;
            public string Nick = "";
            public float Tokens;
            public uint LastRefillTick, LastAcceptTick, LastDupTick, LastRateNoteTick;
            public int AcceptedBurst;
            public string LastDupText = "";
            public readonly List<byte[]> Q = new List<byte[]>();
            public Pos Pos;
        }

        readonly ChatHostConfig _cfg;
        readonly Player[] _p = new Player[MaxClients];
        public ChatHostStats Stats;

        public ChatHost(ChatHostConfig cfg)
        {
            _cfg = cfg ?? new ChatHostConfig();
            if (_cfg.TickHz <= 0) { _cfg.TickHz = 60; }
            if (_cfg.Burst <= 0) { _cfg.Burst = 3; }
            if (_cfg.QueuePerClient <= 0) { _cfg.QueuePerClient = 32; }
            for (int i = 0; i < MaxClients; i++)
            {
                _p[i] = new Player();
            }
        }

        public ChatHostConfig Config => _cfg;

        public void Join(ushort id, string nick)
        {
            if (id >= MaxClients) { return; }
            var p = _p[id];
            p.Used = true;
            p.Ready = false;
            p.Nick = ChatSanitize.SanitizeNick(nick);
            p.Tokens = _cfg.Burst;
            p.HasRefill = true;
            p.Q.Clear();
            p.LastDupText = "";
            p.AcceptedBurst = 0;
        }

        public void Leave(ushort id)
        {
            if (id >= MaxClients) { return; }
            _p[id] = new Player();
        }

        public void SetReady(ushort id, bool ready)
        {
            if (id < MaxClients && _p[id].Used) { _p[id].Ready = ready; }
        }

        public void SetPos(ushort id, float x, float y, float z, bool ok)
        {
            if (id >= MaxClients || !_p[id].Used) { return; }
            if (ok)
            {
                _p[id].Pos = new Pos { X = x, Y = y, Z = z, Ok = true };
            }
        }

        public string Nick(ushort id)
        {
            return id < MaxClients && _p[id].Used ? _p[id].Nick : "";
        }

        public void BroadcastPlayerList(ushort to)
        {
            int n = 0;
            var ids = new ushort[MaxClients];
            var nicks = new string[MaxClients];
            for (ushort i = 0; i < MaxClients; i++)
            {
                if (!_p[i].Used) { continue; }
                ids[n] = i;
                nicks[n] = _p[i].Nick;
                n++;
            }
            Push(to, ChatCodec.EncodePlayerList(ids, nicks, n));
            SetReady(to, true);
        }

        public void AnnounceJoin(ushort id)
        {
            var msg = ChatCodec.EncodePlayerJoined(id, Nick(id));
            var sys = ChatCodec.EncodeSystem(ChatSystemCode.PlayerJoined, id, 0);
            for (ushort i = 0; i < MaxClients; i++)
            {
                if (!_p[i].Used || !_p[i].Ready) { continue; }
                if (i != id) { Push(i, msg); }
                Push(i, sys);
            }
        }

        public void AnnounceLeave(ushort id, byte reason)
        {
            var msg = ChatCodec.EncodePlayerLeft(id, reason);
            var sys = ChatCodec.EncodeSystem(ChatSystemCode.PlayerLeft, id, reason);
            for (ushort i = 0; i < MaxClients; i++)
            {
                if (!_p[i].Used || !_p[i].Ready || i == id) { continue; }
                Push(i, msg);
                Push(i, sys);
            }
        }

        public void HandleSend(ushort from, ChatSend msg, uint tick)
        {
            if (from >= MaxClients || !_p[from].Used) { return; }
            if (!_cfg.Enabled)
            {
                Stats.RejectedDisabled++;
                Push(from, ChatCodec.EncodeSystem(ChatSystemCode.ChatDisabled, ProtocolIds.NoneClientId, 0));
                return;
            }
            if (msg.Scope == (byte)ChatScope.System || msg.Scope > (byte)ChatScope.Whisper)
            {
                Stats.RejectedMalformed++;
                return;
            }
            Refill(from, tick);
            if (!AllowRate(from, tick, msg.Text))
            {
                Stats.RejectedRate++;
                NoteRate(from, tick);
                return;
            }
            var text = ChatSanitize.Sanitize(msg.Text, _cfg.MaxRunes, _cfg.MaxBytes);
            if (text.Length == 0)
            {
                Stats.RejectedEmpty++;
                return;
            }
            var p = _p[from];
            p.LastAcceptTick = tick;
            p.LastDupTick = tick;
            p.LastDupText = msg.Text ?? "";
            p.AcceptedBurst++;
            p.Tokens--;
            if (p.Tokens < 0) { p.Tokens = 0; }
            var rec = Recipients(from, (ChatScope)msg.Scope, msg.TargetClientId);
            if ((ChatScope)msg.Scope == ChatScope.Whisper && rec.Count == 0)
            {
                Stats.RejectedTarget++;
                Push(from, ChatCodec.EncodeSystem(ChatSystemCode.TargetNotFound, msg.TargetClientId, 0));
                return;
            }
            var payload = ChatCodec.EncodeMessage(from, (ChatScope)msg.Scope, tick, text);
            for (int i = 0; i < rec.Count; i++)
            {
                Push(rec[i], payload);
            }
            if ((ChatScope)msg.Scope == ChatScope.All) { Stats.MessagesAll++; }
            else if ((ChatScope)msg.Scope == ChatScope.Local) { Stats.MessagesLocal++; }
            else if ((ChatScope)msg.Scope == ChatScope.Whisper) { Stats.MessagesWhisper++; }
        }

        public List<byte[]> Flush(ushort id, int budget)
        {
            var outList = new List<byte[]>();
            if (id >= MaxClients || !_p[id].Used || !_p[id].Ready || budget <= 0)
            {
                return outList;
            }
            var p = _p[id];
            int sent = 0;
            while (p.Q.Count > 0)
            {
                var msg = p.Q[0];
                if (sent + msg.Length > budget)
                {
                    break;
                }
                p.Q.RemoveAt(0);
                outList.Add(msg);
                sent += msg.Length;
                Stats.BytesOut += (ulong)msg.Length;
            }
            return outList;
        }

        void Refill(ushort id, uint tick)
        {
            var p = _p[id];
            if (!p.HasRefill)
            {
                p.Tokens = _cfg.Burst;
                p.LastRefillTick = tick;
                p.HasRefill = true;
                return;
            }
            if (tick <= p.LastRefillTick)
            {
                return;
            }
            float dt = (tick - p.LastRefillTick) / (float)_cfg.TickHz;
            p.Tokens += dt * _cfg.RefillPerS;
            if (p.Tokens > _cfg.Burst) { p.Tokens = _cfg.Burst; }
            p.LastRefillTick = tick;
        }

        bool AllowRate(ushort id, uint tick, string text)
        {
            var p = _p[id];
            if (!string.IsNullOrEmpty(p.LastDupText) && text == p.LastDupText && _cfg.DuplicateWindowS > 0)
            {
                uint win = (uint)(_cfg.DuplicateWindowS * _cfg.TickHz);
                if (tick - p.LastDupTick <= win)
                {
                    return false;
                }
            }
            if (p.Tokens < 1f)
            {
                return false;
            }
            if (p.LastAcceptTick != 0 && _cfg.MinIntervalMs > 0)
            {
                float elapsedMs = (tick - p.LastAcceptTick) * 1000f / _cfg.TickHz;
                if (elapsedMs > 0 && elapsedMs < _cfg.MinIntervalMs && p.AcceptedBurst >= (int)_cfg.Burst)
                {
                    return false;
                }
                if (elapsedMs >= _cfg.MinIntervalMs)
                {
                    p.AcceptedBurst = 0;
                }
            }
            return true;
        }

        void NoteRate(ushort id, uint tick)
        {
            var p = _p[id];
            uint win = (uint)(_cfg.RateLimitedNotifyS * _cfg.TickHz);
            if (p.LastRateNoteTick != 0 && tick - p.LastRateNoteTick < win)
            {
                return;
            }
            p.LastRateNoteTick = tick;
            Push(id, ChatCodec.EncodeSystem(ChatSystemCode.RateLimited, ProtocolIds.NoneClientId, 0));
        }

        List<ushort> Recipients(ushort from, ChatScope scope, ushort target)
        {
            var outList = new List<ushort>();
            if (scope == ChatScope.All)
            {
                for (ushort i = 0; i < MaxClients; i++)
                {
                    if (_p[i].Used && _p[i].Ready) { outList.Add(i); }
                }
                return outList;
            }
            if (scope == ChatScope.Local)
            {
                var sp = _p[from].Pos;
                float r2 = _cfg.LocalRadiusM * _cfg.LocalRadiusM;
                for (ushort i = 0; i < MaxClients; i++)
                {
                    if (!_p[i].Used || !_p[i].Ready) { continue; }
                    if (i == from) { outList.Add(i); continue; }
                    if (!sp.Ok || !_p[i].Pos.Ok) { continue; }
                    float dx = _p[i].Pos.X - sp.X;
                    float dy = _p[i].Pos.Y - sp.Y;
                    float dz = _p[i].Pos.Z - sp.Z;
                    if (dx * dx + dy * dy + dz * dz <= r2) { outList.Add(i); }
                }
                return outList;
            }
            if (scope == ChatScope.Whisper)
            {
                if (target >= MaxClients || !_p[target].Used || !_p[target].Ready || target == ProtocolIds.NoneClientId)
                {
                    return outList;
                }
                outList.Add(from);
                if (target != from) { outList.Add(target); }
            }
            return outList;
        }

        void Push(ushort id, byte[] payload)
        {
            if (id >= MaxClients || !_p[id].Used) { return; }
            var p = _p[id];
            int dropped = 0;
            while (p.Q.Count >= _cfg.QueuePerClient)
            {
                p.Q.RemoveAt(0);
                dropped++;
            }
            p.Q.Add(payload);
            if (dropped > 0)
            {
                Stats.QueueDropped += (ulong)dropped;
                var note = ChatCodec.EncodeSystem(ChatSystemCode.MessagesDropped, ProtocolIds.NoneClientId, (ushort)dropped);
                while (p.Q.Count >= _cfg.QueuePerClient)
                {
                    p.Q.RemoveAt(0);
                    dropped++;
                    Stats.QueueDropped++;
                }
                p.Q.Add(note);
            }
        }
    }
}
