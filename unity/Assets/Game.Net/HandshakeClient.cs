using System;
using System.Collections.Generic;
using Game.Protocol;
using Game.Sim.Data;

namespace Game.Net
{
    public sealed class HandshakeClient
    {
        readonly UdpTransport _udp;
        readonly ITransport _pipe;
        readonly SimConfig _cfg;
        readonly string _nickname;
        readonly string _password;
        readonly string _mapName;
        readonly byte _skin;
        readonly DiagnosticsState _diag;
        readonly ITimeSource _time;
        readonly ReliableSender _reliable = new ReliableSender();
        readonly List<byte[]> _pendingRel = new List<byte[]>();
        byte[] _sessionKey;
        ulong _sessionId;
        ushort _outSeq;
        ushort _lastInSeq;
        bool _hasInSeq;
        ulong _challenge;
        int _phase;
        double _lastSend;

        public HandshakeClient(UdpTransport udp, SimConfig cfg, string nickname, string password, string mapName,
            DiagnosticsState diag, ITimeSource time, ITransport pipe = null, byte skin = 0)
        {
            _udp = udp;
            _pipe = pipe ?? udp;
            _cfg = cfg;
            _nickname = nickname ?? "player";
            _password = password ?? string.Empty;
            _mapName = mapName ?? "empty";
            _skin = AppearanceCodec.IsValid(skin) ? skin : (byte)SkinId.Aang;
            _diag = diag;
            _time = time;
        }

        public ulong SessionId => _sessionId;
        public byte[] SessionKey => _sessionKey;
        public bool IsConnected => _phase == 3;
        public bool DriveKeepalive = true;

        public void Begin()
        {
            _phase = 0;
            _diag.Connection = ConnectionState.Connecting;
            _diag.StatusText = "connecting";
            _udp.SetState(ConnectionState.Connecting);
            SendRequest();
        }

        public void Disconnect()
        {
            if (_phase == 3 && _sessionKey != null)
            {
                var w = new BitWriter(8);
                w.WriteBits(MessageId.Disconnect, 8);
                var disc = new Disconnect { Reason = 0 };
                disc.Encode(w);
                _reliable.Enqueue(w.ToArray());
                FlushReliable();
            }
            _phase = 0;
            _sessionKey = null;
            _sessionId = 0;
            _diag.Connection = ConnectionState.Disconnected;
            _diag.StatusText = "disconnected";
            _udp.SetState(ConnectionState.Disconnected);
            _pipe.Close();
        }

        public void Update()
        {
            while (_pipe.TryReceive(out _, out var payload))
            {
                HandleDatagram(payload.ToArray());
            }
            if (_phase == 1 && _time.Seconds - _lastSend > 0.4)
            {
                SendRequest();
            }
            else if (_phase == 2 && _time.Seconds - _lastSend > 0.4)
            {
                SendResponse();
            }
            else if (_phase == 3 && DriveKeepalive && _time.Seconds - _lastSend > 0.25)
            {
                SendKeepalive();
            }
        }

        void HandleDatagram(byte[] datagram)
        {
            if (Envelope.TryDecodeHandshake(datagram, out var msgId, out var payload))
            {
                HandleHandshake(msgId, payload);
                return;
            }
            if (_sessionKey == null)
            {
                return;
            }
            if (!Envelope.TryDecodePacket(datagram, _sessionKey, out _, out var seq, out var ack, out var ackBits, out var channel, out var body))
            {
                return;
            }
            _reliable.OnAck(ack, ackBits);
            if (_hasInSeq && !Envelope.SeqGreater(seq, _lastInSeq) && seq != _lastInSeq)
            {
                if (channel == Envelope.ChannelUnreliable)
                {
                    return;
                }
            }
            else
            {
                _lastInSeq = seq;
                _hasInSeq = true;
            }
            if (channel == Envelope.ChannelUnreliable)
            {
                TryApplySnapshot(body);
            }
        }

        void HandleHandshake(byte msgId, byte[] payload)
        {
            var r = new BitReader(payload);
            if (msgId == MessageId.ConnectChallenge)
            {
                if (!ConnectChallenge.TryDecode(ref r, out var ch))
                {
                    return;
                }
                _challenge = ch.Challenge;
                SendResponse();
                return;
            }
            if (msgId == MessageId.ConnectAccept)
            {
                if (!ConnectAccept.TryDecode(ref r, out var acc))
                {
                    return;
                }
                _sessionId = acc.SessionId;
                _sessionKey = Envelope.SessionKey(acc.SessionKey0, acc.SessionKey1);
                _diag.ClientId = acc.ClientId;
                _diag.ServerTick = acc.ServerTick;
                _diag.ConfigHash = acc.SimConfigHash;
                _phase = 3;
                _diag.Connection = ConnectionState.Connected;
                _diag.StatusText = "connected";
                _udp.SetState(ConnectionState.Connected);
                return;
            }
            if (msgId == MessageId.ConnectReject)
            {
                ConnectReject.TryDecode(ref r, out var rej);
                _phase = 0;
                _diag.Connection = ConnectionState.Rejected;
                _diag.RejectReason = ((RejectReason)rej.Reason) + ": " + rej.Detail;
                _diag.StatusText = "rejected";
                _udp.SetState(ConnectionState.Rejected);
            }
        }

        void TryApplySnapshot(byte[] body)
        {
            if (body == null || body.Length < 1)
            {
                return;
            }
            var r = new BitReader(body);
            if (!r.TryReadBits(8, out var id) || id != MessageId.Snapshot)
            {
                return;
            }
            if (!Snapshot.TryDecode(ref r, out var snap))
            {
                return;
            }
            _diag.ServerTick = snap.ServerTick;
            _diag.InterpBuffer = snap.InputBufferHealth;
        }

        void SendRequest()
        {
            var msg = new ConnectRequest
            {
                ProtocolVersion = ProtocolInfo.Version,
                ConfigHash = _cfg.Hash,
                MapHash = ConfigHash.MapHash(_mapName),
                ClientNonce = (ulong)(uint)Environment.TickCount,
                Nickname = _nickname
            };
            var w = new BitWriter(64);
            msg.Encode(w);
            _pipe.Send(Envelope.ChannelUnreliable, Envelope.EncodeHandshake(MessageId.ConnectRequest, w.ToArray()));
            _phase = 1;
            _lastSend = _time.Seconds;
        }

        void SendResponse()
        {
            var msg = new ConnectResponse
            {
                Challenge = _challenge,
                PasswordMac = Envelope.PasswordMac(_password, _challenge),
                Skin = _skin,
                ProtocolVersion = ProtocolInfo.Version,
                ConfigHash = _cfg.Hash,
                MapHash = ConfigHash.MapHash(_mapName),
                Nickname = _nickname
            };
            var w = new BitWriter(80);
            msg.Encode(w);
            _pipe.Send(Envelope.ChannelUnreliable, Envelope.EncodeHandshake(MessageId.ConnectResponse, w.ToArray()));
            _phase = 2;
            _lastSend = _time.Seconds;
        }

        void SendKeepalive()
        {
            var input = new ClientInput
            {
                FirstTick = _diag.LocalTick,
                Count = 1,
                AckSnapshotTick = _diag.ServerTick,
                InterpDelayTicks = 0,
                ClientTimeMs = (ushort)((_time.Seconds * 1000.0) % 65536.0)
            };
            var w = new BitWriter(24);
            w.WriteBits(MessageId.ClientInput, 8);
            input.Encode(w);
            SendFramed(Envelope.ChannelUnreliable, w.ToArray());
        }

        void FlushReliable()
        {
            _reliable.CollectPending(_pendingRel);
            for (int i = 0; i < _pendingRel.Count; i++)
            {
                SendFramed(Envelope.ChannelReliable, _pendingRel[i]);
            }
        }

        void SendFramed(int channel, byte[] payload)
        {
            var pkt = Envelope.EncodePacket(_sessionId, _outSeq, _lastInSeq, 0, channel, payload, _sessionKey);
            _outSeq++;
            _pipe.Send(channel, pkt);
            _lastSend = _time.Seconds;
        }
    }
}
