# Sunum makinesi kurulumu (MacBook M3 Pro)

Sunum Arda'nın MacBook M3 Pro'sunda yapılacak. Cevapları normalde Gemini verir; internet kesilirse ya da Gemini kotası biterse aynı tur makinedeki **Ollama + `qwen3:8b`** ile cevaplanır. Bu belge sıfırdan kurulumu ve sunum günü kontrol listesini içerir.

## 1. Gerekenler

| Araç | Not |
|---|---|
| Xcode komut satırı araçları | `xcode-select --install` |
| Homebrew | https://brew.sh |
| .NET SDK **10.0.3xx** | `global.json` 10.0.300 ve `latestPatch` ister; 10.0.4xx yetmez. https://dotnet.microsoft.com/download/dotnet/10.0 adresinden 10.0.3xx macOS Arm64 yükleyicisi |
| Node.js 20+ | `brew install node` |
| Python 3 | macOS'ta var; yoksa `brew install python` |
| Docker Desktop | **Yerel: Docker Desktop kur** görevi ya da docker.com. **Settings → Resources → Network → Port binding behavior → Localhost by default** zorunlu. Bellek için 4 GB yeterli |
| VS Code + C# Dev Kit | `Erp.code-workspace` ile açılır |
| Ollama | `brew install ollama` ya da https://ollama.com/download (menü çubuğu uygulaması) |

## 2. Projeyi kurma

1. Depoyu çek, sunum dalına geç (ekibin karar verdiği dal; birleşmediyse `cem/local-llm-fallback`).
2. VS Code → **File → Open Workspace from File** → `Erp.code-workspace`.
3. Docker Desktop açıkken **Terminal → Run Task… → Yerel: ilk kurulum**. Supabase, yerel ayarlar, migration ve dokuz sentetik hesap hazırlanır.
4. Giriş bilgileri Git dışındaki `.local/demo-accounts.json` dosyasındadır.

## 3. Yapay zekâ ayarı

`backend/src/Erp.Api/appsettings.Local.json` Git'e girmez. Var olan `Erp` ve `Auth` bölümlerine dokunmadan şu bölümü ekle:

```json
"Knowledge": {
  "Provider": "Gemini",
  "Gemini": {
    "ApiKey": "AI_STUDIO_ANAHTARI",
    "GenerationModel": "gemini-3.5-flash-lite",
    "FallbackGenerationModel": "gemini-3-flash-preview"
  },
  "LocalFallback": true,
  "Ollama": { "GenerationModel": "qwen3:8b" },
  "Recruitment": { "AllowHostedModel": true }
}
```

- `LocalFallback`: Gemini cevap veremezse (bağlantı yok, kota/token bitti, yoğunluk, anahtar reddi) tur yerel modelle tekrarlanır. Bir araç (ör. öneri) çalıştıktan sonra tekrarlanmaz.
- `Recruitment.AllowHostedModel` yalnızca **sentetik** CV'ler içindir; gerçek CV metni Gemini'ye gitmemeli.
- Anahtar sohbete, belgeye veya Git'e yazılmaz.

Yerel modeli indir:

```bash
ollama pull qwen3:8b
```

## 4. Siteyi başlatma ve demo verisi

1. **Site: veritabanıyla başlat** → http://127.0.0.1:3000
2. Administrator ile **AI Assistant → Demo documents** → dört belge "Ready" olunca her birinde **Activate**.
3. Site açıkken **Demo: ornek is hareketlerini yaz**. Tekrar çalıştırmak bir şey yazmaz.

API açılırken yerel model belleğe yüklenir ve 20 dakikada bir tazelenir; ilk yerel cevap yükleme beklemez.

Sohbet kutusunun altındaki **model seçici** varsayılan olarak **Gemini**'dir (Gemini cevap veremezse yerel modele düşer). **Local · qwen3:8b** seçilirse cevaplar doğrudan bu makinedeki modelden gelir. Model değiştirmek yeni sohbet başlatır; seçim tarayıcıda hatırlanır. Sunumda Gemini'de bırakın; yerel modeli göstermek için bir soruda Local'a geçip sonra Gemini'ye dönün.

## 5. Doğrulama

| Kontrol | Beklenen |
|---|---|
| Swagger → `GET /api/v1/assistant/status` | `provider: "Gemini + local fallback"`, detayda `local fallback ollama/qwen3:8b ready` |
| `ollama ps` | `qwen3:8b`, `100% GPU` |
| Hız ölçümü: `ollama run qwen3:8b --verbose "Summarize inventory forecasting in three sentences."` | Sondaki `prompt eval rate` ve `eval rate` değerleri |
| Employee → AI Assistant → "How many days of annual leave do I have left?" | Modeli `gemini-…` |
| **Wi-Fi kapalı** aynı soru | Modeli `ollama/qwen3:8b`, kaynaklı cevap; site ve giriş çalışmaya devam eder (her şey yerel) |
| Backend testleri: **Backend: test et** ve **Backend: PostgreSQL entegrasyon testleri** | Hepsi geçer |

Bu Windows makinesinde (RX 9060 XT) Gemini kesikken yerel cevaplar 5–10 sn sürdü. M3 Pro'da **15–25 sn** bekleyin (tahmin; yukarıdaki ölçümle kesinleşir).

## 6. Yerel moddayken bilinen sınırlar

- **Belge araması Gemini ister.** Belgeler Gemini vektörleriyle indekslidir. Gemini kesikken politika soruları "No source cited" ile işaretlenir; politika sorularını internet varken sor.
- Yerel model biraz daha kısa ve bazen biçim hatalı cevap verebilir (ör. para biriminde `$`). Rakamlar her zaman ERP araçlarından gelir.
- İşe alım AI benzerliği ve belge indeksleme de embedding ister; Gemini kesikken çalışmaz.

## 7. Sunum günü kontrol listesi

- [ ] Şarj adaptörü takılı; **Sistem Ayarları → Pil → Güç adaptörü** ile ekran kapanmasın (ya da terminalde `caffeinate -d`).
- [ ] Rahatsız Etme açık; gereksiz uygulamalar (özellikle tarayıcı sekmeleri) kapalı. 18 GB'ta model ~5,6 GB, Docker ~3–4 GB kullanır.
- [ ] Docker Desktop → Supabase konteynerleri `healthy`; **Site: veritabanıyla başlat** çalışıyor.
- [ ] `ollama ps` → `qwen3:8b` yüklü.
- [ ] Her sunum rolüyle bir soru sorulup cevap alındı (modeli ısıtır, girişleri doğrular).
- [ ] Salon internetine bağlı; yedek olarak telefondan hotspot hazır.
- [ ] Tarayıcı yakınlaştırması projeksiyona uygun (Cmd + / Cmd −).
