package metrics

import (
	"encoding/json"
	"fmt"
	"net/http"
	"sync/atomic"
)

// Snapshot is a point-in-time view for /healthz (SRV-052, SRV-060).
type Snapshot struct {
	OK                 bool    `json:"ok"`
	ProtocolVersion    uint16  `json:"protocol_version"`
	ConfigHash         string  `json:"config_hash"`
	MapHash            string  `json:"map_hash"`
	Listen             string  `json:"listen"`
	Name               string  `json:"name"`
	Slots              int     `json:"slots"`
	Players            int     `json:"players"`
	ServerTick         uint32  `json:"server_tick"`
	TickHz             int     `json:"tick_hz"`
	SnapshotHz         int     `json:"snapshot_hz"`
	TimeoutS           int     `json:"timeout_s"`
	ChatEnabled        bool    `json:"chat_enabled"`
	ChatMaxBytes       int     `json:"chat_max_bytes"`
	ChatMaxRunes       int     `json:"chat_max_runes"`
	ChatBurst          int     `json:"chat_burst"`
	ChatRefillPerS     float64 `json:"chat_refill_per_s"`
	ChatMinIntervalMs  int     `json:"chat_min_interval_ms"`
	ChatLocalRadiusM   float64 `json:"chat_local_radius_m"`
	ChatQueuePerClient int     `json:"chat_queue_per_client"`
	ChatBytesPerTick   int     `json:"chat_bytes_per_tick"`
	LogChatText        bool    `json:"log_chat_text"`
}

type Registry struct {
	TickOverruns          atomic.Uint64
	TicksSkipped          atomic.Uint64
	PacketsDropped        atomic.Uint64
	HandshakeDrop         atomic.Uint64
	BytesIn               atomic.Uint64
	BytesOut              atomic.Uint64
	Players               atomic.Int64
	ServerTick            atomic.Uint32
	InputStarved          atomic.Uint64
	InputLate             atomic.Uint64
	LagCompRejected       atomic.Uint64
	ChatMessagesAll       atomic.Uint64
	ChatMessagesLocal     atomic.Uint64
	ChatMessagesWhisper   atomic.Uint64
	ChatRejectedRate      atomic.Uint64
	ChatRejectedMalformed atomic.Uint64
	ChatBytesOut          atomic.Uint64
	ChatQueueDropped      atomic.Uint64

	Health func() Snapshot
}

func (r *Registry) Handler() http.Handler {
	mux := http.NewServeMux()
	mux.HandleFunc("/healthz", func(w http.ResponseWriter, _ *http.Request) {
		w.Header().Set("Content-Type", "application/json")
		s := Snapshot{OK: true}
		if r.Health != nil {
			s = r.Health()
		}
		_ = json.NewEncoder(w).Encode(s)
	})
	mux.HandleFunc("/metrics", func(w http.ResponseWriter, _ *http.Request) {
		w.Header().Set("Content-Type", "text/plain; version=0.0.4")
		_, _ = fmt.Fprintf(w, "tick_overruns_total %d\n", r.TickOverruns.Load())
		_, _ = fmt.Fprintf(w, "ticks_skipped_total %d\n", r.TicksSkipped.Load())
		_, _ = fmt.Fprintf(w, "packets_dropped_total %d\n", r.PacketsDropped.Load())
		_, _ = fmt.Fprintf(w, "handshake_dropped_total %d\n", r.HandshakeDrop.Load())
		_, _ = fmt.Fprintf(w, "bandwidth_in_bytes_total %d\n", r.BytesIn.Load())
		_, _ = fmt.Fprintf(w, "bandwidth_out_bytes_total %d\n", r.BytesOut.Load())
		_, _ = fmt.Fprintf(w, "players_connected %d\n", r.Players.Load())
		_, _ = fmt.Fprintf(w, "server_tick %d\n", r.ServerTick.Load())
		_, _ = fmt.Fprintf(w, "input_starved_total %d\n", r.InputStarved.Load())
		_, _ = fmt.Fprintf(w, "input_late_total %d\n", r.InputLate.Load())
		_, _ = fmt.Fprintf(w, "lagcomp_rejected_total %d\n", r.LagCompRejected.Load())
		_, _ = fmt.Fprintf(w, "chat_messages_total{scope=\"all\"} %d\n", r.ChatMessagesAll.Load())
		_, _ = fmt.Fprintf(w, "chat_messages_total{scope=\"local\"} %d\n", r.ChatMessagesLocal.Load())
		_, _ = fmt.Fprintf(w, "chat_messages_total{scope=\"whisper\"} %d\n", r.ChatMessagesWhisper.Load())
		_, _ = fmt.Fprintf(w, "chat_rejected_total{reason=\"rate\"} %d\n", r.ChatRejectedRate.Load())
		_, _ = fmt.Fprintf(w, "chat_rejected_total{reason=\"malformed\"} %d\n", r.ChatRejectedMalformed.Load())
		_, _ = fmt.Fprintf(w, "chat_bytes_out_total %d\n", r.ChatBytesOut.Load())
		_, _ = fmt.Fprintf(w, "chat_queue_dropped_total %d\n", r.ChatQueueDropped.Load())
	})
	return mux
}
