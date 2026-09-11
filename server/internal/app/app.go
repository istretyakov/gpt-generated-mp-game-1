package app

import (
	"context"
	"encoding/json"
	"flag"
	"fmt"
	"log/slog"
	"net/http"
	"os"
	"os/signal"
	"path/filepath"
	"strconv"
	"syscall"
	"time"

	"mpgame/server/internal/chat"
	"mpgame/server/internal/config"
	"mpgame/server/internal/logx"
	"mpgame/server/internal/metrics"
	"mpgame/server/internal/protocol"
	"mpgame/server/internal/room"
	"mpgame/server/internal/session"
	"mpgame/server/internal/sim"
	"mpgame/server/internal/transport"
	"mpgame/server/internal/world"
)

type Settings struct {
	Port               int     `json:"port"`
	MaxPlayers         int     `json:"max_players"`
	Name               string  `json:"name"`
	Password           string  `json:"password"`
	Map                string  `json:"map"`
	TickHz             int     `json:"tick_hz"`
	SnapshotHz         int     `json:"snapshot_hz"`
	TimeoutS           int     `json:"timeout_s"`
	MetricsAddr        string  `json:"metrics_addr"`
	LogLevel           string  `json:"log_level"`
	ConfigDir          string  `json:"config_dir"`
	ListenHost         string  `json:"listen_host"`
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

func DefaultSettings() Settings {
	return Settings{
		Port:               7777,
		MaxPlayers:         16,
		Name:               "dev",
		Map:                "empty",
		TickHz:             60,
		SnapshotHz:         30,
		TimeoutS:           10,
		MetricsAddr:        "127.0.0.1:9100",
		LogLevel:           "info",
		ConfigDir:          "../sim-spec/config",
		ListenHost:         "0.0.0.0",
		ChatEnabled:        true,
		ChatMaxBytes:       200,
		ChatMaxRunes:       120,
		ChatBurst:          3,
		ChatRefillPerS:     0.5,
		ChatMinIntervalMs:  500,
		ChatLocalRadiusM:   40,
		ChatQueuePerClient: 32,
		ChatBytesPerTick:   512,
	}
}

func LoadSettings(path string, args []string) (Settings, error) {
	s := DefaultSettings()
	if path != "" {
		if raw, err := os.ReadFile(path); err == nil {
			if err := json.Unmarshal(raw, &s); err != nil {
				return s, err
			}
		}
	}
	fs := flag.NewFlagSet("gameserver", flag.ContinueOnError)
	fs.IntVar(&s.Port, "port", s.Port, "UDP port")
	fs.IntVar(&s.MaxPlayers, "max-players", s.MaxPlayers, "slot count")
	fs.StringVar(&s.Name, "name", s.Name, "server name")
	fs.StringVar(&s.Password, "password", s.Password, "optional password")
	fs.StringVar(&s.Map, "map", s.Map, "map id")
	fs.IntVar(&s.TickHz, "tick-hz", s.TickHz, "simulation tick rate")
	fs.IntVar(&s.SnapshotHz, "snapshot-hz", s.SnapshotHz, "snapshot rate")
	fs.StringVar(&s.MetricsAddr, "metrics-addr", s.MetricsAddr, "http metrics bind")
	fs.StringVar(&s.LogLevel, "log-level", s.LogLevel, "slog level")
	fs.StringVar(&s.ConfigDir, "config-dir", s.ConfigDir, "sim-spec config directory")
	fs.BoolVar(&s.ChatEnabled, "chat-enabled", s.ChatEnabled, "enable text chat")
	fs.BoolVar(&s.LogChatText, "log-chat-text", s.LogChatText, "log chat message text")
	if err := fs.Parse(args); err != nil {
		return s, err
	}
	return s, nil
}

func Run(ctx context.Context, s Settings) error {
	if os.Getenv("GOGC") == "" {
		_ = os.Setenv("GOGC", "400")
	}
	log := logx.New(s.LogLevel)
	cfgDir := s.ConfigDir
	if !filepath.IsAbs(cfgDir) {
		if wd, err := os.Getwd(); err == nil {
			cfgDir = filepath.Clean(filepath.Join(wd, cfgDir))
		}
	}
	_, cfgHash, err := config.LoadDir(cfgDir)
	if err != nil {
		return fmt.Errorf("load sim config: %w", err)
	}
	mapHash := config.MapHash(s.Map)
	worldInfo := world.Info{Name: s.Map, Hash: mapHash}

	listen := s.ListenHost + ":" + strconv.Itoa(s.Port)
	udp, err := transport.Listen(listen, 256)
	if err != nil {
		return err
	}
	defer udp.Close()

	met := &metrics.Registry{}
	hub := session.NewHub(log, session.Settings{
		ProtocolVersion: protocol.Version,
		ConfigHash:      cfgHash,
		MapHash:         mapHash,
		Password:        s.Password,
		MaxPlayers:      s.MaxPlayers,
		Timeout:         time.Duration(s.TimeoutS) * time.Second,
	}, udp)
	simCfg := sim.DefaultConfig()
	if raw, err := os.ReadFile(filepath.Join(cfgDir, "sim.json")); err == nil {
		simCfg = sim.ConfigFromJSON(string(raw))
	}
	if raw, err := os.ReadFile(filepath.Join(cfgDir, "vehicles.json")); err == nil {
		sim.ApplyVehicleJSON(&simCfg, string(raw))
	}
	if raw, err := os.ReadFile(filepath.Join(cfgDir, "weapons.json")); err == nil {
		sim.ApplyWeaponJSON(&simCfg, string(raw))
	}
	if s.TickHz > 0 {
		simCfg.TickHz = s.TickHz
	}
	simu := sim.New(simCfg, sim.FlatGround())
	hub.ServerTick = func() uint32 { return simu.Tick() }
	chatCfg := chat.DefaultConfig()
	chatCfg.Enabled = s.ChatEnabled
	if s.ChatMaxBytes > 0 {
		chatCfg.MaxBytes = s.ChatMaxBytes
	}
	if s.ChatMaxRunes > 0 {
		chatCfg.MaxRunes = s.ChatMaxRunes
	}
	if s.ChatBurst > 0 {
		chatCfg.Burst = float64(s.ChatBurst)
	}
	if s.ChatRefillPerS > 0 {
		chatCfg.RefillPerS = s.ChatRefillPerS
	}
	if s.ChatMinIntervalMs > 0 {
		chatCfg.MinIntervalMs = s.ChatMinIntervalMs
	}
	if s.ChatLocalRadiusM > 0 {
		chatCfg.LocalRadiusM = float32(s.ChatLocalRadiusM)
	}
	if s.ChatQueuePerClient > 0 {
		chatCfg.QueuePerClient = s.ChatQueuePerClient
	}
	if s.ChatBytesPerTick > 0 {
		chatCfg.BytesPerTick = s.ChatBytesPerTick
	}
	chatCfg.LogText = s.LogChatText
	chatCfg.TickHz = s.TickHz
	rm := room.New(log, simu, hub, met, s.TickHz, s.SnapshotHz, udp.Inbox(), chatCfg)

	met.Health = func() metrics.Snapshot {
		return metrics.Snapshot{
			OK:                 true,
			ProtocolVersion:    protocol.Version,
			ConfigHash:         fmt.Sprintf("%016x", cfgHash),
			MapHash:            fmt.Sprintf("%016x", mapHash),
			Listen:             listen,
			Name:               s.Name,
			Slots:              s.MaxPlayers,
			Players:            int(met.Players.Load()),
			ServerTick:         met.ServerTick.Load(),
			TickHz:             s.TickHz,
			SnapshotHz:         s.SnapshotHz,
			TimeoutS:           s.TimeoutS,
			ChatEnabled:        chatCfg.Enabled,
			ChatMaxBytes:       chatCfg.MaxBytes,
			ChatMaxRunes:       chatCfg.MaxRunes,
			ChatBurst:          int(chatCfg.Burst),
			ChatRefillPerS:     chatCfg.RefillPerS,
			ChatMinIntervalMs:  chatCfg.MinIntervalMs,
			ChatLocalRadiusM:   float64(chatCfg.LocalRadiusM),
			ChatQueuePerClient: chatCfg.QueuePerClient,
			ChatBytesPerTick:   chatCfg.BytesPerTick,
			LogChatText:        chatCfg.LogText,
		}
	}

	httpSrv := &http.Server{Addr: s.MetricsAddr, Handler: met.Handler()}
	go func() {
		if err := httpSrv.ListenAndServe(); err != nil && err != http.ErrServerClosed {
			log.Error("metrics http", "err", err)
		}
	}()

	log.Info("server start",
		"protocol_version", protocol.Version,
		"config_hash", fmt.Sprintf("%016x", cfgHash),
		"map_hash", fmt.Sprintf("%016x", worldInfo.Hash),
		"listen", listen,
		"slots", s.MaxPlayers,
		"name", s.Name,
		"tick_hz", s.TickHz,
		"snapshot_hz", s.SnapshotHz,
		"timeout_s", s.TimeoutS,
		"metrics_addr", s.MetricsAddr,
		"chat_enabled", chatCfg.Enabled,
		"chat_max_bytes", chatCfg.MaxBytes,
		"chat_max_runes", chatCfg.MaxRunes,
		"chat_burst", chatCfg.Burst,
		"chat_refill_per_s", chatCfg.RefillPerS,
		"chat_min_interval_ms", chatCfg.MinIntervalMs,
		"chat_local_radius_m", chatCfg.LocalRadiusM,
		"chat_queue_per_client", chatCfg.QueuePerClient,
		"chat_bytes_per_tick", chatCfg.BytesPerTick,
	)

	go rm.Run()

	<-ctx.Done()
	hub.BroadcastKick(protocol.KickReasonShutdown)
	time.Sleep(500 * time.Millisecond)
	rm.Stop()
	_ = udp.Close()
	shCtx, cancel := context.WithTimeout(context.Background(), time.Second)
	defer cancel()
	_ = httpSrv.Shutdown(shCtx)
	log.Info("server stopped")
	return nil
}

func Main() {
	cfgPath := "server.json"
	s, err := LoadSettings(cfgPath, os.Args[1:])
	if err != nil {
		fmt.Fprintln(os.Stderr, err)
		os.Exit(2)
	}
	ctx, stop := signal.NotifyContext(context.Background(), os.Interrupt, syscall.SIGTERM)
	defer stop()
	if err := Run(ctx, s); err != nil {
		slog.Error("fatal", "err", err)
		os.Exit(1)
	}
}
