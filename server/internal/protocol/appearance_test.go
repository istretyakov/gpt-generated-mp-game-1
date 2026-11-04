package protocol

import "testing"

func TestAppearanceDecodeAndTruncation(t *testing.T) {
	for skin := uint8(SkinIdAang); skin <= uint8(SkinIdKatara); skin++ {
		w := NewWriter(nil)
		PlayerAppearance{ClientId: 63, Skin: skin}.Encode(w)
		appearance, ok := DecodePlayerAppearance(NewReader(w.Bytes()))
		if !ok || appearance.ClientId != 63 || appearance.Skin != skin {
			t.Fatal("appearance round trip")
		}
		for n := 0; n < len(w.Bytes()); n++ {
			if _, ok := DecodePlayerAppearance(NewReader(w.Bytes()[:n])); ok {
				t.Fatal("truncated appearance accepted")
			}
		}
	}
}
