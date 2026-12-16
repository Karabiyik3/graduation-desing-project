# S09 AI Asistan (Cem)

Asistan, kullanıcının **yalnızca yetkili olduğu** şirket belgelerinden ve ERP kayıtlarından, kaynak göstererek yanıt verir. Kod `backend/src/Erp.Api/Knowledge/` klasöründedir. Sohbet, kaynak açma, bilgi bankası (Administrator) ve öneri onayı `frontend/src/pages/assistant.tsx` sayfasındadır. Şema `Persistence/Migrations/20261126090000_KnowledgeSchema.cs` ile kurulur.

Aynı model bağlantısı B15–B17 ve B20c özelliklerini de çalıştırır: belgeden satın alma önerisi, stok/nakit tahmini açıklamaları, anomali uyarıları, pano anlatıcısı, satın alma onay özeti, sürdürülebilirlik açıklayıcısı ve işe alım AI'ı (aşağıda).

## Kurulum (bir kez)

1. **Model anahtarı.** Git dışındaki `backend/src/Erp.Api/appsettings.Local.json` dosyasına şu bölümü ekle. Var olan `Erp`/`Auth` bölümlerini silme.

   ```json
   "Knowledge": {
     "Provider": "Gemini",
     "Gemini": { "ApiKey": "AI_STUDIO_ANAHTARI" }
   }
   ```

   Anahtarı dosyaya yazmak istemezsen `GEMINI_API_KEY` ortam değişkeni de olur. Ücretsiz Gemini katmanında gönderilen içerik Google tarafından ürün geliştirmede kullanılabilir; yalnızca sentetik veri gönder.

   Varsayılan model `gemini-3.5-flash`. Yoğunluk (503/429) veya 20 sn içinde cevap gelmezse tur, araç çalışmadan önceyse `FallbackGenerationModel` (`gemini-3.5-flash-lite`) ile tekrarlanır; bir araç (ör. öneri) çalıştıktan sonra yedeğe geçilmez. Kalıcı olarak başka model için `"Gemini": { "GenerationModel": "..." }`.

   **İşe alım AI'ı (B20c)** CV metnini modele gönderir. Gemini ile yalnızca sentetik CV'ler için `"Recruitment": { "AllowHostedModel": true }` ekle; kapalıyken bu uçlar `503 cv_ai_disabled` döner. Ollama ile CV makinede kalır.

2. **Şema.** VS Code'da **Terminal → Run Task… → Veritabani: migration uygula**. `knowledge` şeması, pgvector ve `erp_runtime` yetkileri kurulur. ERP tabloları değişmez.

3. **Siteyi başlat.** **Site: veritabanıyla başlat** → `.local/demo-accounts.json` içindeki **Administrator** hesabıyla gir → **AI Assistant** → **Demo documents**. Dört belge "Ready" olunca her birinde **Activate**.

4. **Demo geçmişi.** Site çalışırken **Demo: ornek is hareketlerini yaz** görevi (`scripts/demo-activity.py`) normal API'den sentetik tedarikçi, sipariş, üretim, satış, fatura, enerji ve bir ilan + üç CV yazar. Tahmin, anomali ve işe alım ekranları bu geçmişle anlamlıdır. Tekrar çalıştırmak bir şey yazmaz.

## Gemini + yerel yedek (`LocalFallback`)

`"Provider": "Gemini"` ile birlikte `"LocalFallback": true` verilirse Gemini cevap veremediğinde (bağlantı yok, kota/token bitti, yoğunluk, zaman aşımı, anahtar reddi) aynı tur `Ollama.GenerationModel` ile cevaplanır. Bir araç çalıştıktan sonra tur tekrarlanmaz. Belge araması Gemini embedding'ine bağlı kalır; Gemini kesikken "kullanılamıyor" bilgisi döner, ERP araçları çalışır. API açılırken yerel model belleğe yüklenir. Durum ucu her iki modeli de `models` listesinde gösterir; sohbetteki model seçici bu listeyi kullanır (varsayılan `gemini`, `local` yalnızca yerel model hazırsa seçilebilir; `POST /api/v1/assistant/questions` gövdesinde `"model"`). Sunum makinesi kurulumu: [MAC-DEMO-SETUP.md](MAC-DEMO-SETUP.md).

## Açık kaynak model (Ollama)

[Ollama](https://ollama.com) kurulduktan sonra:

```
ollama pull qwen3:8b
ollama pull nomic-embed-text
```

`"Provider": "Ollama"` yap ve API'yi yeniden başlat. Bilgi bankasında eski modelle indekslenmiş belgelerde "Model changed" uyarısı görünür. **Re-index** yeni bir sürüm (`1.0-r2`) oluşturur. Sürüm hazır olunca aktifleştir. Eski cevaplardaki kaynaklar bozulmaz. Zayıf makinede `"Ollama": { "GenerationModel": "qwen3:4b" }` kullan.

## Demo senaryosu (~5 dk)

| Hesap | Soru | Beklenen |
|---|---|---|
| Manager | Yapay zekâ ile hazırlanan satın alma taslağı yine de onay gerektirir mi? | Procurement Policy Section 3'ten kaynaklı yanıt (SC07) |
| Manager | Hafta sonu mesai ücreti oranı nedir? | Yanıt yok: İK belgesi Manager için hiç aranmaz (SC10) |
| HR Officer | Aynı soru | Compensation Guideline Section 3'ten yanıt |
| Warehouse Officer | DEMO-RAW ürününden hangi depoda ne kadar stok var? | `get_stock` ile ERP kaydı ve [T1] kaynağı. Hiç hareket yoksa boş olduğunu söyler; önce mal kabulü yap. |
| Employee | Bu yıl kaç gün iznim kaldı? | `get_my_leave` ile kişisel bakiye |
| Herhangi biri | Şirketin uzaktan çalışma politikası nedir? | Belgede yok, uydurmadan söyler (SC11) |
| Purchasing Officer | AI-SUP tedarikçisinden 10 TL birim fiyatla 5 adet DEMO-RAW için satın alma taslağı hazırla. | `propose_purchase_draft` bekleyen bir öneri oluşturur; sipariş oluşmaz. AI Assistant sayfasında **Confirm** sonrası sipariş **Draft** olarak açılır (AI05) |
| Employee | 7–8 Aralık için yıllık izin talebi hazırla. | `propose_own_leave` bekleyen öneri; onaydan sonra talep **Pending** olur ve İK karar verir (AI06) |
| Manager | Hangi ürünler yakında tükenecek ve hangi anomaliler var? | `get_stock_forecast` + `get_anomalies`; DEMO-FINISHED kritik, DEMO-PO-003 fiyatı, olası mükerrer fatura (B16/B17) |
| Manager | Son 7 günde satın almada kim işlem yaptı? Denetim kaydına bak. | `get_audit_events`; yalnızca `audit.read` (B17) |

### Ekranlarda (canlı mod)

| Hesap | Ekran | Beklenen |
|---|---|---|
| Manager | Dashboard → **Summarise my day** | Yetkili sayaçlar, tahmin, nakit ve anomalilerden `[F1]` kaynaklı brifing; anomali ve nakit kartları |
| Manager | Purchasing → DEMO-PO-003 → **Summarise this order** | Fiyat geçmişi, anomali ve stok kapsamıyla onay özeti; karar onaylayanda kalır |
| Manager | Sustainability → **Explain indicators** | Ölçülen/tahmini/bilinmeyen ayrımı; bilinmeyen sıfır sayılmaz |
| Purchasing Officer | Stock Levels → **Propose purchase** | Tahmin satırından sahip onaylı satın alma önerisi |
| Purchasing Officer | AI Assistant → **Choose document** (sentetik PDF fatura) | Tedarikçi/ürün eşleşir, tanınmayan satır uyarılır; öneride ve onaydan sonra siparişin **Documents** kartında kaynak belge (B15) |
| HR Officer | Recruitment → DEMO Warehouse analyst → **AI match** / **Suggest keywords with AI** / aday → **AI comparison** | Ayrı AI benzerliği sütunu (kural puanı değişmez), korunan özellik içermeyen öneriler, `[S1]` cümle kaynaklı özet (B20c) |

Kaynak etiketine tıklamak belge pasajını açar. Bu istek her seferinde yeniden yetkilendirilir (AI07).

## Güvenlik kuralları

- Model hiçbir zaman SQL, tablo adı veya rol görmez. Yalnızca kullanıcının izinlerine göre seçilen sabit araçları çağırabilir. Her araç Yusuf'un `IErpTools` adaptöründen geçer ve izinler orada yeniden denetlenir.
- Belge araması, aktif sürümlerde ve kullanıcının **güncel** `erp.user_roles` kayıtlarıyla eşleşen rollerde yapılır. Yetkisiz pasaj modele hiç gönderilmez.
- Belge metni güvenilmeyen veri sayılır; içindeki talimatlar uygulanmaz.
- Kaynak göstermeyen cevap ekranda "No source cited" olarak işaretlenir.
- Model sağlayıcısı kapalıysa yalnızca asistan `503 ai_model_unavailable` döner; ERP çalışmaya devam eder (SC12).
- Model yalnızca o turda kullanıcıya sunulan araçları çalıştırabilir; listede olmayan bir araç adı `tool_not_available` alır.
- Asistan yazma yapmaz, yalnızca **öneri** hazırlar (mesaj başına en fazla bir). Tedarikçi, ürün, miktar, fiyat ve tarih kullanıcının söylediğinden alınır; eksikse model sorar. Kodlar sunucuda kimliklere çevrilir, çalışan kimliği güncel kullanıcıdan gelir. Öneriyi yalnızca sahibi, 15 dakika içinde onaylayabilir; onay normal Commerce/HR servisinden geçer ([AI-INTEGRATION.md](AI-INTEGRATION.md)).

## Uç noktalar

| SDD | Yol |
|---|---|
| AI01 | `POST /api/v1/knowledge/documents` (multipart: file, title, version, roles) |
| AI02 | `POST /api/v1/knowledge/versions/{id}/activate` · `/deactivate` · `/index` |
| AI03 + AI04 | `POST /api/v1/assistant/questions` `{ "question": "...", "sessionId": null }` |
| AI07 | `GET /api/v1/assistant/sources/{id}` |
| Durum | `GET /api/v1/assistant/status` · `GET /api/v1/knowledge/documents` |
| B15 | `POST /api/v1/ai/document-proposals` `{ fileName, contentBase64 }` · `POST/GET /api/v1/attachments` · `GET /api/v1/attachments/{id}/file` |
| B16/B17 | `GET /api/v1/insights/stock-forecast` · `/cash-flow` · `/anomalies` · `POST /api/v1/insights/narratives` `{ topic, orderId?, language? }` |
| B20c | `POST/GET /api/v1/job-postings/{id}/ai-match` · `POST /api/v1/job-postings/{id}/keyword-suggestions` · `POST /api/v1/applications/{id}/ai-summary` · bakım: `--anonymize-cvs` |

## SDD'den bilinçli farklar

- AI03 ve AI04 tek sohbet ucunda birleşti. Model belge aramayı da bir araç olarak kullanır.
- Belge dosyası, Supabase Storage yerine sürüm satırında (`bytea`) tutulur. Yerel kurulum tek parça kalır.
- Bilgi bankası yalnızca UTF-8 `.txt`/`.md` belgeleri kabul eder. (Satın alma belgeleri ve CV'ler PdfPig/OpenXml ile PDF/DOCX okur; bilgi bankasına aynı okuyucu eklenebilir.)
- B15 belge ekleri de Storage yerine PostgreSQL'de, değişmez satırlarda tutulur (kullanıcı kararı).
- B15 "fatura önerisi" ve B20c "anahtar kelime önerisi `ai_proposals` ile" yapılmadı: AGENTS.md üçüncü bir AI yazma eylemine izin vermiyor. Anahtar kelimelerde İK önerileri normal ilan güncellemesiyle kendisi ekler.

## Sırada

- `knowledge.action_proposals` tablosu kullanılmıyor; öneriler `erp.ai_proposals` tablosunda. Tabloyu kaldırmak ayrı, yıkıcı olmayan bir migration kararı.
- Held-out soru seti ve AIQ01–AIQ03 değerlendirmesi.
- Fatura önerisi için üçüncü AI yazma eylemine izin verilip verilmeyeceği ekip kararıdır.
