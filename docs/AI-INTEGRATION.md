# S09 ile backend bağlantısı

Yusuf'un sınırı `IErpTools` arayüzü ve normal ERP iş servisleridir. Cem'in S09 kodu (sohbet, RAG, model bağlantısı, `knowledge` şeması) birleştirmeyle `backend/src/Erp.Api/Knowledge/` altına girdi ve ERP verisine yalnızca bu arayüzden ulaşır; ayrıntı [S09-ASSISTANT.md](S09-ASSISTANT.md).

## Hazır okuma adaptörleri

`backend/src/Erp.Contracts/Erp/IErpTools.cs` sabit ve tipli çağrıları tanımlar. `ErpTools` her çağrıda doğrulanmış HTTP bağlamından güncel ERP kullanıcısını ve izinlerini tekrar çözer. İstemci/model actor, rol, SQL, metot veya tablo adı sağlayamaz.

- Stok: ürün/depo kimlikleri, sayfalama, kaynak kimlikleri, miktar/değer ve sorgu zamanı.
- Malzeme ihtiyacı: belirli reçete sürümü ve depo için ihtiyaç/eksik; üretim okuma/yönetim izni gerekir.
- Finans özeti: yalnızca yetkili toplam ve adetler; İK/ücret veya ayrıntılı muhasebe dökümü verilmez.
- Kişisel izin: çalışan kimliği sunucudaki güncel kullanıcı eşleştirmesinden alınır.
- Enerji: yetkili kapsam, ayrı taşıyıcı/birim grupları, hesap yöntemi ve bilinmeyen veri gerekçeleri.
- Stok tükenme tahmini (B16): `inventory.read`; son pencere çıkışı, gün cinsinden stok, tükenme tarihi, önerilen miktar ve son onaylı alım tedarikçisi/fiyatı.
- Nakit akışı tahmini (B16): `finance.detail` veya `finance.summary`; açık faturalar ve kasa/banka bakiyesiyle 30/60/90 gün.
- Anomaliler (B17): fiyat, mükerrer fatura ve fire kuralları; her kural ailesi çağıranın kendi yetkisine göre süzülür.
- Denetim kaydı (B17): `audit.read`; kim/ne/ne zaman/sonuç, payload ve metadata dönmez.

Bu hesaplar deterministiktir (`InsightService`); AI yalnızca sonucu açıklar.

## Yazma akışı: öneri ve sahip onayı

AI yalnızca iki sabit eylem **önerebilir**: `CreatePurchaseDraft` ve `RequestOwnLeave`. Öneri `erp.ai_proposals` tablosunda saklanır ve onaylanana kadar hiçbir iş etkisi yoktur.

| Uç | Ne yapar |
|---|---|
| `POST /api/v1/ai/proposals/purchase-draft` | `Command<{ partnerId, lines[] }>`; satın alma taslağı yetkisi gerekir. Sipariş numarası sunucuda üretilir. |
| `POST /api/v1/ai/proposals/own-leave` | `Command<{ startDate, endDate, category }>`; bağlı personel kaydı gerekir. Çalışan kimliği girdiden alınmaz. |
| `GET /api/v1/ai/proposals` | Yalnızca çağıranın kendi önerileri. |
| `POST /api/v1/ai/proposals/{id}/confirm` | `{ expectedVersion }`; yalnızca öneri sahibi. |
| `POST /api/v1/ai/proposals/{id}/reject` | `{ expectedVersion }`; yalnızca öneri sahibi. |
| `GET /api/v1/ai/tools/{stock,material-requirements,finance-summary,own-leave,energy}` | Beş okuma aracı; her çağrıda güncel yetki. |

Onay tek bir serializable transaction'da çalışır ve model/kullanıcı cevabı beklemez:

1. Öneri satırı `FOR UPDATE` ile kilitlenir. Sahip, eylem türü, `Pending` durumu, sürüm, 15 dakikalık süre ve içerik özeti (SHA-256) doğrulanır. Başkasının önerisi `404` döner.
2. Güncel ERP actor ve yetki yeniden çözülür; rol kaldırıldıysa `403`.
3. Normal `CommerceService.SaveAsync` (sonuç **Draft**; ayrıca onaya gönderme ve yetkili karar gerekir) veya `HumanResourcesService.RequestOwnAsync` (sonuç **Pending**; İK kararı gerekir) aynı transaction'da çağrılır.
4. Öneri `Executed` + `result_id`, `command_requests` idempotency kaydı ve başarı audit'i birlikte commit edilir. Aynı onayın tekrarı ek iş etkisi üretmeden aynı sonucu döndürür.

İstemci/model `confirmed=true`, actor, rol veya sahiplik gönderemez. Model SQL, tablo veya metot adı veremez; yalnızca bu sabit tipli uçlar vardır. S09 asistanı aynı `ProposePurchaseDraftAsync` / `ProposeOwnLeaveAsync` metotlarını `propose_purchase_draft` ve `propose_own_leave` araçlarıyla çağırır; yalnızca bekleyen öneri oluşturur, onaylayamaz ([S09-ASSISTANT.md](S09-ASSISTANT.md)). Web istemcisinin AI Asistan sayfası canlı modda öneri listesini ve onay/ret düğmelerini gösterir.
