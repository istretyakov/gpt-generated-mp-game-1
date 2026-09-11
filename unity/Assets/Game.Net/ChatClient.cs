using System;
using System.Collections.Generic;
using Game.Protocol;

namespace Game.Net
{
    public struct ChatLine
    {
        public ChatScope Scope;
        public ChatSystemCode SystemCode;
        public ushort FromClientId;
        public ushort ActorClientId;
        public ushort Arg;
        public uint ServerTick;
        public string Text;
        public string Display;
        public double ReceivedAt;
        public string ExtraName;
        public bool IsSystem;
        public bool IsLocalEcho;
    }

    public sealed class ChatClient
    {
        readonly ITransport _transport;
        readonly ITimeSource _time;
        readonly ChatLine[] _hist;
        readonly HashSet<ushort> _muted = new HashSet<ushort>();
        readonly Dictionary<ushort, string> _nicks = new Dictionary<ushort, string>();
        readonly ushort[] _listIds = new ushort[64];
        readonly string[] _listNicks = new string[64];
        int _histHead;
        int _histCount;
        string _lastWhisperNick = "";
        ushort _localId;
        int _historyCap;

        public ChatClient(ITransport transport, ITimeSource time, int historyLines = 100)
        {
            _transport = transport;
            _time = time;
            _historyCap = historyLines > 0 ? historyLines : 100;
            _hist = new ChatLine[_historyCap];
        }

        public bool Enabled { get; private set; } = true;
        public bool Dirty { get; set; }
        public int Count => _histCount;
        public ushort LocalId => _localId;
        public int HistoryCap => _historyCap;

        public void SetLocalId(ushort id)
        {
            _localId = id;
        }

        public void RegisterSelf(ushort id, string nick)
        {
            _localId = id;
            _nicks[id] = ChatSanitize.SanitizeNick(nick);
        }

        public string DisplayName(ushort id)
        {
            if (_nicks.TryGetValue(id, out var n) && !string.IsNullOrEmpty(n))
            {
                return n;
            }
            return "Player #" + id;
        }

        public bool TryGetNick(ushort id, out string nick)
        {
            return _nicks.TryGetValue(id, out nick);
        }

        public bool IsMuted(ushort id)
        {
            return _muted.Contains(id);
        }

        public ChatLine LineAt(int indexFromOldest)
        {
            int i = (_histHead - _histCount + indexFromOldest + _historyCap) % _historyCap;
            return _hist[i];
        }

        public bool HandlePayload(ReadOnlySpan<byte> payload)
        {
            if (payload.Length < 1)
            {
                return false;
            }
            var copy = payload.ToArray();
            var r = new BitReader(copy);
            if (!r.TryReadBits(8, out var mid))
            {
                return false;
            }
            if (mid == MessageId.ChatMessage)
            {
                if (!ChatMessage.TryDecode(ref r, out var m))
                {
                    return false;
                }
                if (_muted.Contains(m.FromClientId) && m.FromClientId != _localId)
                {
                    return true;
                }
                Push(new ChatLine
                {
                    Scope = (ChatScope)m.Scope,
                    FromClientId = m.FromClientId,
                    ServerTick = m.ServerTick,
                    Text = m.Text ?? "",
                    ExtraName = m.FromClientId == _localId ? _lastWhisperNick : "",
                    IsSystem = false,
                    IsLocalEcho = m.FromClientId == _localId,
                    ReceivedAt = _time != null ? _time.Seconds : 0
                });
                return true;
            }
            if (mid == MessageId.ChatSystem)
            {
                if (!ChatSystem.TryDecode(ref r, out var m))
                {
                    return false;
                }
                if ((ChatSystemCode)m.Code == ChatSystemCode.ChatDisabled)
                {
                    Enabled = false;
                }
                Push(new ChatLine
                {
                    IsSystem = true,
                    SystemCode = (ChatSystemCode)m.Code,
                    ActorClientId = m.ActorClientId,
                    Arg = m.Arg,
                    ReceivedAt = _time != null ? _time.Seconds : 0
                });
                return true;
            }
            if (mid == MessageId.PlayerList)
            {
                if (!ChatCodec.TryDecodePlayerList(ref r, _listIds, _listNicks, out var n))
                {
                    return false;
                }
                _nicks.Clear();
                for (int i = 0; i < n; i++)
                {
                    _nicks[_listIds[i]] = _listNicks[i];
                }
                Dirty = true;
                return true;
            }
            if (mid == MessageId.PlayerJoined)
            {
                if (!PlayerJoined.TryDecode(ref r, out var m))
                {
                    return false;
                }
                _nicks[m.ClientId] = m.Nickname;
                Dirty = true;
                return true;
            }
            if (mid == MessageId.PlayerLeft)
            {
                if (!PlayerLeft.TryDecode(ref r, out var m))
                {
                    return false;
                }
                _nicks.Remove(m.ClientId);
                Dirty = true;
                return true;
            }
            return false;
        }

        public bool TrySubmit(string raw, out string localError)
        {
            localError = null;
            if (!Enabled)
            {
                localError = "Chat is disabled.";
                return false;
            }
            if (raw == null)
            {
                return false;
            }
            raw = raw.TrimEnd('\r', '\n');
            if (raw.Length == 0 || IsWhitespace(raw))
            {
                return false;
            }
            if (raw[0] == '/')
            {
                return HandleCommand(raw, out localError);
            }
            return Send(ChatScope.All, ProtocolIds.NoneClientId, raw, out localError);
        }

        public bool Send(ChatScope scope, ushort target, string text, out string localError)
        {
            localError = null;
            if (!Enabled)
            {
                localError = "Chat is disabled.";
                return false;
            }
            if (string.IsNullOrWhiteSpace(text))
            {
                return false;
            }
            if (_transport == null)
            {
                localError = "No transport.";
                return false;
            }
            if (scope == ChatScope.Whisper)
            {
                _lastWhisperNick = DisplayName(target);
            }
            var bytes = ChatCodec.EncodeSend(scope, target, text);
            _transport.Send(1, bytes);
            return true;
        }

        bool HandleCommand(string raw, out string err)
        {
            err = null;
            var parts = SplitWs(raw);
            if (parts.Length == 0)
            {
                return false;
            }
            var cmd = parts[0].ToLowerInvariant();
            if (cmd == "/help")
            {
                PushLocal("Commands: /help /clear /mute /unmute /w");
                return true;
            }
            if (cmd == "/clear")
            {
                _histCount = 0;
                Dirty = true;
                return true;
            }
            if (cmd == "/mute")
            {
                if (parts.Length < 2)
                {
                    err = "Usage: /mute <id|nick>";
                    PushLocal(err);
                    return true;
                }
                if (!ResolvePlayer(parts[1], out var id))
                {
                    err = "Player not found.";
                    PushLocal(err);
                    return true;
                }
                _muted.Add(id);
                PushLocal("Muted " + DisplayName(id));
                return true;
            }
            if (cmd == "/unmute")
            {
                if (parts.Length < 2)
                {
                    _muted.Clear();
                    PushLocal("Unmuted all");
                    return true;
                }
                if (!ResolvePlayer(parts[1], out var id))
                {
                    err = "Player not found.";
                    PushLocal(err);
                    return true;
                }
                _muted.Remove(id);
                PushLocal("Unmuted " + DisplayName(id));
                return true;
            }
            if (cmd == "/w" || cmd == "/whisper")
            {
                if (parts.Length < 3)
                {
                    err = "Usage: /w <nick> <text>";
                    PushLocal(err);
                    return true;
                }
                if (!ResolvePlayer(parts[1], out var id))
                {
                    err = "Player not found.";
                    PushLocal(err);
                    return true;
                }
                var text = raw.Substring(raw.IndexOf(parts[1], StringComparison.Ordinal) + parts[1].Length).Trim();
                return Send(ChatScope.Whisper, id, text, out err);
            }
            err = "Unknown command.";
            PushLocal(err);
            return true;
        }

        bool ResolvePlayer(string token, out ushort id)
        {
            id = 0;
            if (ushort.TryParse(token, out var num))
            {
                id = num;
                return true;
            }
            foreach (var kv in _nicks)
            {
                if (string.Equals(kv.Value, token, StringComparison.OrdinalIgnoreCase))
                {
                    id = kv.Key;
                    return true;
                }
            }
            return false;
        }

        void PushLocal(string text)
        {
            Push(new ChatLine
            {
                IsSystem = true,
                Text = text,
                Display = text,
                ReceivedAt = _time != null ? _time.Seconds : 0
            });
        }

        void Push(ChatLine line)
        {
            line.Display = Format(in line);
            _hist[_histHead] = line;
            _histHead = (_histHead + 1) % _historyCap;
            if (_histCount < _historyCap)
            {
                _histCount++;
            }
            Dirty = true;
        }

        public string Format(in ChatLine line)
        {
            if (line.IsSystem)
            {
                if (!string.IsNullOrEmpty(line.Text) && line.SystemCode == ChatSystemCode.None)
                {
                    return line.Text;
                }
                var actor = line.ActorClientId == ProtocolIds.NoneClientId ? "" : DisplayName(line.ActorClientId);
                switch (line.SystemCode)
                {
                    case ChatSystemCode.PlayerJoined: return actor + " joined";
                    case ChatSystemCode.PlayerLeft: return actor + " left";
                    case ChatSystemCode.PlayerKicked: return actor + " was kicked";
                    case ChatSystemCode.ServerShutdown: return "Server shutting down";
                    case ChatSystemCode.RateLimited: return "Too many messages, wait";
                    case ChatSystemCode.MessageTooLong: return "Message too long";
                    case ChatSystemCode.TargetNotFound: return "Player not found";
                    case ChatSystemCode.ChatDisabled: return "Chat is disabled";
                    case ChatSystemCode.MessagesDropped: return line.Arg + " messages dropped";
                    default: return actor;
                }
            }
            var nick = DisplayName(line.FromClientId);
            if (line.Scope == ChatScope.Local)
            {
                return "[LOC] " + nick + ": " + line.Text;
            }
            if (line.Scope == ChatScope.Whisper)
            {
                if (line.FromClientId == _localId)
                {
                    var to = string.IsNullOrEmpty(line.ExtraName) ? _lastWhisperNick : line.ExtraName;
                    return "[W→" + to + "] " + line.Text;
                }
                return "[W←" + nick + "] " + line.Text;
            }
            return "[ALL] " + nick + ": " + line.Text;
        }

        static bool IsWhitespace(string s)
        {
            for (int i = 0; i < s.Length; i++)
            {
                if (!char.IsWhiteSpace(s[i]))
                {
                    return false;
                }
            }
            return true;
        }

        static string[] SplitWs(string s)
        {
            var list = new List<string>(4);
            int i = 0;
            while (i < s.Length)
            {
                while (i < s.Length && char.IsWhiteSpace(s[i])) { i++; }
                if (i >= s.Length) { break; }
                int start = i;
                while (i < s.Length && !char.IsWhiteSpace(s[i])) { i++; }
                list.Add(s.Substring(start, i - start));
            }
            return list.ToArray();
        }
    }
}
