package main
import (
  "encoding/hex"
  "fmt"
  "hash/fnv"
  "os"
  "mpgame/server/internal/protocol"
)
func dump(name string, b []byte) { fmt.Printf("%s %s\n", name, hex.EncodeToString(b)) }
func main() {
  raw, _ := os.ReadFile("proto/schema/protocol.yaml")
  h := fnv.New64a(); h.Write(raw)
  fmt.Printf("schema %016x\n", h.Sum64())
  dump("empty", protocol.EncodeChatSend(protocol.ChatSend{TargetClientId: protocol.NoneClientId, Text: ""}))
  b := make([]byte, 200); for i := range b { b[i] = 'a' }
  dump("max", protocol.EncodeChatSend(protocol.ChatSend{TargetClientId: protocol.NoneClientId, Text: string(b)}))
  dump("emoji", protocol.EncodeChatSend(protocol.ChatSend{TargetClientId: protocol.NoneClientId, Text: "😀😀"}))
  dump("trunc", protocol.EncodeChatSend(protocol.ChatSend{TargetClientId: protocol.NoneClientId, Text: protocol.TruncateUTF8Bytes("ab😀", 4)}))
  dump("msg", protocol.EncodeChatMessage(protocol.ChatMessage{FromClientId: 1, ServerTick: 42, Text: "hi"}))
  w := protocol.NewWriter(nil)
  protocol.ConnectRequest{ProtocolVersion: 5, ConfigHash: 1, MapHash: 2, ClientNonce: 9, Nickname: "test"}.Encode(w)
  dump("connect", w.Bytes())
}
