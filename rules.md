# Görev Takip ve Kapsam Kuralları

Bu kurallar `plan.md` ve `todo.md` için geçerlidir. `graduation-desing-project/AGENTS.md` Yusuf’un backend/veritabanı kapsamını ve teknik sınırları tanımlar. Kullanıcının açık yeni talimatı bu kapsamı güncelleyebilir; aksi halde bu sınırlar korunur.

## Görev işaretleme

- `[ ]` yapılmamış veya devam eden görev.
- `[x]` iş gerçekten uygulanmış ve gerekli doğrulama yapılmış görev.
- `[~]` kapsamdan çıkarılmış/ertelenmiş görev; gerekçe yazılır.
- Kısmi ilerlemede ana görev `[ ]` kalır, yapılan alt işler ayrı gösterilir.
- Test/build çalıştırılmadıysa başarılı yazılmaz. Kontrol kutusu yalnızca kodun varlığına veya taslak dokümana dayanarak işaretlenmez.
- Plan/todo’da kayıtlı B00 `[x]` durumu AGENTS.md’de belirtilen 3 Kasım 2026 doğrulamasına dayanır; yeni çalışma sırasında doğrulama tekrar edilmediyse bunu yapılmış gibi raporlama.
- Öncelikler: `P0` önceki bağımlılık/MVP gereği, `P1` sonraki kapsam içi iş, `P2` sonraki sürüm/kararı bekleyen iş.

## Yetki ve sahiplik sınırları

- Yusuf’un uygulama kapsamı S02–S08 ve S10 backend/veritabanı işidir; ortak DTO/arayüz sözleşmeleri, backend testleri ve yerel çalıştırma belgeleri dahildir.
- S01 Web Client ve React/frontend kodu, bileşen, stil, navigasyon veya frontend paketi Yusuf’un kapsamı değildir; frontend sahibi Arda’dır.
- S09 Knowledge and AI uygulaması, yedi AI servisi ve dokuz AI tablosu Cem’in kapsamıdır. RAG, chunking, embedding, vektör arama, prompt, sohbet koordinasyonu, model sağlayıcı bağlantısı ve AI değerlendirmesi Yusuf’un görevlerine eklenmez.
- Yusuf S10 içindeki kontrollü ERP araç adaptörlerini geliştirir; AI’dan gelen veriyi güvenilir saymaz. Actor, güncel yetki, kayıt sahipliği, sürüm ve iş kurallarını backend’de doğrular.
- AI yazma bağlantısı yalnızca sözleşmede belirlenen `CreatePurchaseDraft` ve `RequestOwnLeave` işlemlerini normal ERP servislerine delege eder. Yeni AI yazma işlemi veya onay atlama yolu eklenmez.
- AI entegrasyonu için gerekli ortak DTO/transaction/güven sözleşmesi yoksa bağımlılığı kaydet; Cem’in uygulamasını yazma.
- Genel amaçlı ERP, tek şirket ve birden fazla depo sınırında kalır. Yeni modül, mikroservis, kuyruk, entegrasyon veya teknoloji yığını ekleme.

## Dosya ve ortam sınırları

- Başlangıç kod kökü mevcut repo düzenine göre `backend/` olabilir; önce repo ve mevcut kodu incele.
- `frontend/`, S09 klasörleri ve mockup kaynaklarına kod değişikliği yapma.
- RAD/SDD/VPP/mockup ve belge üretim kaynaklarını uygulama bahanesiyle değiştirme.
- Başkasının değişikliğini geri alma veya üzerine yazma.
- Yerel çalışma ve yerel Supabase/Docker hedeflenir; buluta yayın yok.
- Secret, parola, bağlantı dizesi veya gerçek kişisel veriyi kod, Git, seed ya da loga koyma.
- Gerçek hesap açma, bulut hizmeti satın alma, dışarı veri gönderme, canlı yayınlama ve yıkıcı migration bu görevlerin otomatik yetkisi değildir.

## Teknik ve iş kuralı kontrolü

- Backend, .NET modular monolith; EF Core/Npgsql ve Supabase PostgreSQL yönünü izler. Sürüm seçerken mevcut SDK ve uyumluluk bilgilerini kontrol et.
- ERP iş verisine tarayıcıdan doğrudan tablo yazma erişimi verme. Supabase Auth yalnızca kimliği doğrular; ERP rolleri güncel `app_users`/rol eşleştirmelerinden çözülür.
- Para `decimal`; para alanları 2, miktar/ara maliyet alanları tasarıma göre 4 basamak hassasiyet kullanır. Demo vergi/bordro değerlerini mevzuat garantisi gibi sunma.
- Teslimat, mal kabul ve üretim tamamlamayı ilişkili stok/finans/sonuç/audit etkileriyle tek transaction’da tamamla; alt servis bağımsız commit etmez.
- Kesinleşmiş stok/muhasebe geçmişini düzenleme/silme; bağlantılı düzeltme/ters kayıt kullan.
- Düzenlenebilir kayıtlarda sürüm kontrolü; kritik bakiyelerde kısa süreli kilit ve sabit kilit sırası uygula.
- Kritik komutlarda `requestId` + içerik bağı kullan. Aynı istek ek etki yaratmaz; aynı kimlik ve farklı içerik çakışmadır.
- Kullanıcı/AI onayı veya dış çağrı beklerken DB transaction’ını açık tutma.
- Enerjide `Measured`, `Estimated`, `Unknown` ayrımını, birim ve kaynağı koru; eksik veriyi sıfır varsayma.

## Tamamlanma ölçütleri

### Backend görevi

- İlgili servis/şema mevcut backend mimarisiyle ve yalnızca izinli dosya alanında uygulanmıştır.
- Actor, güncel rol/izin, kayıt sahipliği ve hassas alan filtreleri sunucu tarafında doğrulanmıştır.
- İşlem sınırı, sürüm/transaction/idempotency ve audit gereksinimleri karşılanmıştır.
- İlgili doğrulama gerçekten çalıştırılmıştır; çalıştırılamayan kontroller ve bağımlılıklar açıkça yazılmıştır.
- Entegrasyon, secret güvenliği ve mevcut ekip sınırları ihlal edilmemiştir.

### Frontend ekranının plan/todo’daki temsilî işi

Frontend görevleri yalnızca ürün akışını ve backend sözleşmesini tarif eder; Yusuf’un uygulama listesi değildir. Ekran çalışır demek için Arda’nın frontend’i ve API entegrasyonu ayrı ayrı tamamlanmış olmalıdır. Statik mockup veya sentetik fixture gerçek backend entegrasyonu sayılmaz.

## Belgeler arası tutarlılık

- `plan.md` aşama, ekran akışı, sahiplik ve backend milestone’larını; `todo.md` Yusuf’un somut backend işlerini tutar.
- Ekran kimliklerini (UI01–UI42) backend görevi açıklamasında koru; ekranı yazma yetkisi vermez.
- `todo.md`’ye yalnızca Yusuf’un izinli backend/veritabanı işi eklenir. Arda/Cem görevleri bağımlılık veya entegrasyon sınırı olarak not edilir.
- Kapsam dışı ihtiyaç varsa gerekçeyi ve bağımlılığı kaydet, kapsamı sessizce genişletme.
- Değişiklik sonunda dosyaları, gerçek doğrulama sonuçlarını, kapsam denetimini ve kalan bağımlılıkları raporla.
