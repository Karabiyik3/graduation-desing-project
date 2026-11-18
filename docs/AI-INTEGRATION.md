# S09 ile backend bağlantısı

Yusuf'un sınırı `IErpTools` arayüzü ve normal ERP iş servisleridir. Bu repoda sohbet, belge işleme, RAG, embedding, model bağlantısı veya S09 tablosu bulunmaz.

## Hazır okuma adaptörleri

`backend/src/YusufErp.Contracts/Erp/IErpTools.cs` sabit ve tipli çağrıları tanımlar. `ErpTools` her çağrıda doğrulanmış HTTP bağlamından güncel ERP kullanıcısını ve izinlerini tekrar çözer. İstemci/model actor, rol, SQL, metot veya tablo adı sağlayamaz.

- Stok: ürün/depo kimlikleri, sayfalama, kaynak kimlikleri, miktar/değer ve sorgu zamanı.
- Malzeme ihtiyacı: belirli reçete sürümü ve depo için ihtiyaç/eksik; üretim okuma/yönetim izni gerekir.
- Finans özeti: yalnızca yetkili toplam ve adetler; İK/ücret veya ayrıntılı muhasebe dökümü verilmez.
- Kişisel izin: çalışan kimliği sunucudaki güncel kullanıcı eşleştirmesinden alınır.
- Enerji: yetkili kapsam, ayrı taşıyıcı/birim grupları, hesap yöntemi ve bilinmeyen veri gerekçeleri.

## Yazma entegrasyonu bekliyor

Yalnızca `CreatePurchaseDraft` ve `RequestOwnLeave` adları ayrılmıştır. İki metot da şu anda `503 ai_confirmation_contract_pending` ile kapalıdır. Bunlar çalışan bir AI eylemi veya tamamlanmış B09 yazması olarak sunulmamalıdır. Normal kullanıcıların ERP API üzerinden yaptığı satın alma taslağı/kişisel izin işlemleri ayrı olarak kendi yetki ve transaction kurallarıyla çalışır.

Cem'in S09 modülü ile aşağıdaki sınır birlikte uygulanıp test edilmelidir:

1. S09 önerisini sahip, durum, süre, beklenen sürüm ve sabit eylem türüyle sunucuda doğrula; `confirmed=true` gibi istemci/model beyanı kullanma.
2. Öneriyi kısa bir veritabanı transaction'ında kilitle; bu transaction model cevabı veya kullanıcı onayı beklemez.
3. Güncel ERP actor/yetki ve kaynak sürümlerini aynı transaction içinde yeniden kontrol et.
4. Aynı `ErpDbContext` ve çağıranın sahip olduğu transaction ile normal Commerce/HR servisini kullan. Alt servisler `SaveChanges` yapabilir, bağımsız commit yapamaz.
5. Önerinin terminal sonucu, iş kayıtları, idempotency sonucu ve başarı audit kaydı birlikte commit edilir. Tekrar çağrı ek iş etkisi üretmez.
6. Yanlış sahip, süresi geçmiş/değişmiş öneri, kaldırılan rol, değişmiş kaynak ve üçüncü yazma eylemi reddedilir.

Bu bir entegrasyon gereksinimidir; Cem'in öneri saklama/onay uygulaması bu çalışmada yazılmamıştır. Arayüzde kırıcı değişiklikten önce ekip sözleşmesi netleştirilmelidir.
