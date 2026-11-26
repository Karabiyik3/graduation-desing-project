# S09 AI Asistan (Cem)

Asistan, kullanıcının **yalnızca yetkili olduğu** şirket belgelerinden ve ERP kayıtlarından, kaynak göstererek yanıt verir. Kod `backend/src/YusufErp.Api/Knowledge/` klasöründe, ekran `frontend/src/live/assistant.tsx` dosyasındadır. Şema `Persistence/Migrations/20261126090000_KnowledgeSchema.cs` ile kurulur.

## Kurulum (bir kez)

1. **Model anahtarı.** Git dışındaki `backend/src/YusufErp.Api/appsettings.Local.json` dosyasına şu bölümü ekle. Var olan `Erp`/`Auth` bölümlerini silme.

   ```json
   "Knowledge": {
     "Provider": "Gemini",
     "Gemini": { "ApiKey": "AI_STUDIO_ANAHTARI" }
   }
   ```

   Anahtarı dosyaya yazmak istemezsen `GEMINI_API_KEY` ortam değişkeni de olur. Ücretsiz Gemini katmanında gönderilen içerik Google tarafından ürün geliştirmede kullanılabilir; yalnızca sentetik veri gönder.

2. **Şema.** VS Code'da **Terminal → Run Task… → Veritabani: migration uygula**. `knowledge` şeması, pgvector ve `erp_runtime` yetkileri kurulur. ERP tabloları değişmez.

3. **Siteyi başlat.** **Site: veritabanıyla başlat** → `.local/demo-accounts.json` içindeki **Administrator** hesabıyla gir → **AI Asistan** → **Demo belgeleri**. Dört belge "Hazır" olunca her birinde **Aktifleştir**.

## Açık kaynak model (Ollama)

[Ollama](https://ollama.com) kurulduktan sonra:

```
ollama pull qwen3:8b
ollama pull nomic-embed-text
```

`"Provider": "Ollama"` yap ve API'yi yeniden başlat. Bilgi bankasında eski modelle indekslenmiş belgelerde "Model değişti" uyarısı görünür. **Yeniden indeksle** yeni bir sürüm (`1.0-r2`) oluşturur. Sürüm hazır olunca aktifleştir. Eski cevaplardaki kaynaklar bozulmaz. Zayıf makinede `"Ollama": { "GenerationModel": "qwen3:4b" }` kullan.

## Demo senaryosu (~5 dk)

| Hesap | Soru | Beklenen |
|---|---|---|
| Manager | Yapay zekâ ile hazırlanan satın alma taslağı yine de onay gerektirir mi? | Procurement Policy Section 3'ten kaynaklı yanıt (SC07) |
| Manager | Hafta sonu mesai ücreti oranı nedir? | Yanıt yok: İK belgesi Manager için hiç aranmaz (SC10) |
| HR Officer | Aynı soru | Compensation Guideline Section 3'ten yanıt |
| Warehouse Officer | DEMO-RAW ürününden hangi depoda ne kadar stok var? | `get_stock` ile ERP kaydı ve [T1] kaynağı. Hiç hareket yoksa boş olduğunu söyler; önce mal kabulü yap. |
| Employee | Bu yıl kaç gün iznim kaldı? | `get_my_leave` ile kişisel bakiye |
| Herhangi biri | Şirketin uzaktan çalışma politikası nedir? | Belgede yok, uydurmadan söyler (SC11) |

Kaynak etiketine tıklamak belge pasajını açar. Bu istek her seferinde yeniden yetkilendirilir (AI07).

## Güvenlik kuralları

- Model hiçbir zaman SQL, tablo adı veya rol görmez. Yalnızca kullanıcının izinlerine göre seçilen sabit araçları çağırabilir. Her araç Yusuf'un `IErpTools` adaptöründen geçer ve izinler orada yeniden denetlenir.
- Belge araması, aktif sürümlerde ve kullanıcının **güncel** `erp.user_roles` kayıtlarıyla eşleşen rollerde yapılır. Yetkisiz pasaj modele hiç gönderilmez.
- Belge metni güvenilmeyen veri sayılır; içindeki talimatlar uygulanmaz.
- Kaynak göstermeyen cevap ekranda "Kaynak gösterilmedi" olarak işaretlenir.
- Model sağlayıcısı kapalıysa yalnızca asistan `503 ai_model_unavailable` döner; ERP çalışmaya devam eder (SC12).

## Uç noktalar

| SDD | Yol |
|---|---|
| AI01 | `POST /api/v1/knowledge/documents` (multipart: file, title, version, roles) |
| AI02 | `POST /api/v1/knowledge/versions/{id}/activate` · `/deactivate` · `/index` |
| AI03 + AI04 | `POST /api/v1/assistant/questions` `{ "question": "...", "sessionId": null }` |
| AI07 | `GET /api/v1/assistant/sources/{id}` |
| Durum | `GET /api/v1/assistant/status` · `GET /api/v1/knowledge/documents` |

## SDD'den bilinçli farklar

- AI03 ve AI04 tek sohbet ucunda birleşti. Model belge aramayı da bir araç olarak kullanır.
- Belge dosyası, Supabase Storage yerine sürüm satırında (`bytea`) tutulur. Yerel kurulum tek parça kalır.
- Bu sürüm yalnızca UTF-8 `.txt`/`.md` belgeleri kabul eder. PDF için `PdfPig` paketi eklenecek.

## Sırada

- **AI05/AI06 öneri ve onay:** `CreatePurchaseDraft` ve `RequestOwnLeave`. `knowledge.action_proposals` tablosu hazır. Yusuf'un `ErpTools` içindeki iki metodu hâlâ `503 ai_confirmation_contract_pending` döndürür. Ortak transaction sözleşmesi Yusuf'la birlikte bağlanacak; bkz. [AI-INTEGRATION.md](AI-INTEGRATION.md).
- Held-out soru seti ve AIQ01–AIQ03 değerlendirmesi.
