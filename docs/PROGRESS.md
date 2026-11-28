# Yusuf çalışma durumu

## 28 Kasım 2026 — Birleştirme, canlı AI ve yol haritası B14–B17, B20c

`arda/frontend` dalı birleştirildi (YusufErp → Erp; S09 `Knowledge` kodu yeni projeye taşındı). Cem'in onayıyla S09 tarafında: asistan iki öneri aracını kullanır, sohbet ekranı Arda'nın asistan sayfasına uyarlandı, Gemini bağlandı (yoğunlukta araç çalışmadan önceyse yedek model). Yeni işler: B15 belge ekleri (PostgreSQL) ve belgeden satın alma önerisi; B16 stok/nakit tahmini; B17 anomali uyarıları, pano anlatıcısı, onay özeti, sürdürülebilirlik açıklayıcısı, denetim soru-cevabı; B20c AI benzerliği sütunu, anahtar kelime önerisi, aday özeti ve `--anonymize-cvs` saklama görevi. Ek, yıkıcı olmayan `AiDocumentsRecruitment` migration'ı yerel çalışma veritabanına `.local/backups/` yedeğinden sonra uygulandı; tutarlılık kontrolü geçti.

**110/110 backend testi geçti** (Windows'ta `ERP_POSTGRES_TESTS=1`, PostgreSQL testleri dahil, hiç atlanan yok). Gerçek Gemini ile canlı API'de bütün asistan araçları, anlatıcı konuları, sentetik PDF faturadan öneri ve işe alım AI'ı denendi. Playwright ile tarayıcıda 11 senaryo geçti: Manager pano/onay özeti/asistan/sürdürülebilirlik, Purchasing Officer sohbetten ve tahminden öneri + belgeden öneri + siparişte kaynak belge, Warehouse Officer yetki sınırı, Accountant nakit akışı, Administrator bilgi bankası, HR Officer işe alım AI'ı. Çalışma veritabanına `scripts/demo-activity.py` ile sentetik demo geçmişi ve deneme önerileri/taslak siparişleri yazıldı. B15 fatura önerisi ve `ai_proposals` ile anahtar kelime önerisi AGENTS.md'nin iki AI yazma eylemi sınırı nedeniyle yapılmadı.

## 27 Kasım 2026 — AI öneri/onay yazmaları ve İngilizce istemci

`CreatePurchaseDraft` ve `RequestOwnLeave` artık `503` döndürmüyor. AI önerisi `erp.ai_proposals` tablosuna yazılır (ek, yıkıcı olmayan `AiProposals` migration'ı). Öneri sahibi ayrıca onayladığında tek transaction'da normal Commerce/HR servisine delege edilir. Ayrıntı: [S09 bağlantı sözleşmesi](AI-INTEGRATION.md). Web istemcisinin bütün metinleri İngilizceye çevrildi; AI Asistan sayfası canlı modda öneri onay/ret listesini gösterir.

**78/78 backend testi geçti** (birim 56, PostgreSQL 22). Migration yerel çalışma veritabanına uygulanmadan önce `.local/backups/` altına yedek alındı; `erp_runtime` yeni tabloda INSERT/UPDATE yetkisine sahip, DELETE yetkisi yok. Gerçek Supabase hesaplarıyla canlı API'de satın alma önerisi → sahip dışı onay `404` → sahip onayı → **Draft** sipariş ve izin önerisi → ret akışı denendi. Bu deneme çalışma veritabanına `AI-SMOKE-SUP` tedarikçisi, bir `AI-PO-` taslak siparişi ve öneri kayıtları ekledi. Sohbet/model sağlayıcısı bağlı değildir.

## 25 Kasım 2026 — Yerel siteden PostgreSQL’e

VS Code üzerinden çalışan canlı sitede dört ayrı Supabase hesabı kullanıldı. Purchasing Officer `WEB-TEST-2511-SAT` siparişini gönderdi, Manager onayladı, Warehouse Officer 10 adet mal kabulü yaptı. Sayfa yeniden yüklendiğinde stok 10 adetti. Bağımsız PostgreSQL sorguları ürünün 250 stok değerini ve siparişin mal kabulü, stok hareketi ve yevmiye fişi bağlantılarını doğruladı. Accountant mal kabulünden 250 tutarında fatura kaydedip ödemesini girdi. Fatura listesi yeniden yüklendiğinde kalan bakiye 0 oldu. Aynı stoktan 11 adet çıkış denemesi sitede HTTP 409 olarak göründü. PostgreSQL miktarı 10 olarak korudu. Bu sentetik kayıtlar yerel çalışma veritabanında görülebilir.

Dokuz rolün izin verilen menüleri tarayıcıda açıldı. Manager ile muhasebe sayfasına doğrudan gidildiğinde erişim reddedildi. Canlı ve demo istemci derlemeleri, 49 uygulama testi ve ayrı PostgreSQL veritabanları kullanan 19 entegrasyon testi geçti. Canlı formların yanı sıra bütün ERP uçları yerel Swagger üzerinden incelenebilir. [VS Code başlangıcı ve test adımları](../README.md#siteyi-vs-codedan-açma)

## 19 Kasım 2026 — Canlı web istemcisi için okuma alanları

Web istemcisinin `live` modu için geriye dönük uyumlu okuma alanları eklendi: kullanıcı rolleri, sipariş/fatura/üretim kayıt tarihleri, stok hareket türü ve kapsam yetkisine göre süzülen enerji kaynağı listesi. Migration gerekmedi; mevcut `CreatedAt` ve hareket türü kolonları kullanıldı. Enerji listesi ve ayrıntısı aynı görünürlük kuralını (`CanReadEnergySource`) paylaşır.

**76/76 backend testi geçti** (birim 56, PostgreSQL entegrasyonu 20). Yeni testler enerji görünürlük kuralını ve yeni okuma alanlarını gerçek PostgreSQL üzerinde denetler. Yerel API'ye dokuz sentetik hesapla istemcinin gönderdiği biçimde okuma ve yazma istekleri gönderildi; istemcinin veri yükleyicisi dokuz rolde hatasız çalıştı. Testler yerel çalışma veritabanına sentetik smoke kayıtları ekledi (`SMK-`, `SAT-`, `URT-` önekli).

## 18 Kasım 2026 — Arda’nın istemcisiyle bağlantı

Arda’nın `fdd2792` ve `c21d895` commit’leri Yusuf’un dalının geçmişine alındı. VS Code görevleri ile README iki ekibin adımlarını içeriyor. Backend’e yetkili muhasebe fişi listesi ve ayrıntısı, üretim malzeme satırı için tahmini maliyet ve listelerde `totalCount` alanı eklendi. [İstemci için API ayrıntıları](BACKEND-WORKFLOWS.md#ardanın-web-istemcisiyle-yerel-bağlantı)

VS Code üzerinden **49/49 backend testi ve 19/19 PostgreSQL entegrasyon testi geçti**. Yeni üç senaryo fişin ters kayıt ve satır bağlantılarını, depo ortalamasından plan maliyetini ve S09 araçlarının kişisel erişim/onay sınırlarını denetler.

Web istemcisinin mevcut Supabase ve API modülleri, Vite proxy ve yerel ERP birlikte çalıştırıldı. İki sentetik hesapta gerçek girişten sonra `/api/v1/me` beklenen kullanıcıları döndürdü. Manager personel ve fiş listelerinde 403 aldı. Accountant fiş listesini okudu ve iki toplam alanı eşleşti. Bu doğrulama istemci modülleri üzerinden yapıldı. Ekranda gerçek oturumdan iş ekranlarına geçişi Arda, sunucuda öneri onayını Cem bağlayacak. İki AI yazması bu onayı bekliyor.

## 16 Kasım 2026 — Backend doğrulaması

Yusuf'un S02–S08/S10 kapsamındaki normal ERP backend'i yerelde uygulanıp doğrulandı. **B01–B08 tamamlandı; B09 dashboard, audit ve beş okuma adaptörü hazır; B09 AI yazma entegrasyonu Cem'in S09 sözleşmesini bekliyor. B10 backend kontrolleri tamamlandı.** Bu kayıt bütün ekip projesinin veya AI entegrasyonunun tamamlandığı anlamına gelmez.

Uygulama, derleme, testler, Supabase CLI, migration, seed ve yedek işlemleri yalnızca VS Code görevleri/F5 üzerinden çalıştırıldı. Docker Desktop yardımcı servisleri yerelde çalıştırıyor. Kullanıcı **Localhost by default** ayarını uyguladı; gateway ve PostgreSQL bağlantıları yalnızca `127.0.0.1`/`::1` üzerinde doğrulandı. Bulut kurulumu yapılmadı.

## Uygulanan kapsam

| İş grubu | Sonuç |
|---|---|
| B00 başlangıç | Tek .NET host, ortak DTO, güvenli hatalar/correlation ID, OpenAPI/Swagger ve VS Code görevleri |
| B01 veritabanı | Özel `erp` şemasında 41 tablo, EF migration, FK/UNIQUE/CHECK/sürüm alanları, sınırlı `erp_runtime` hesabı ve açık sentetik seed |
| B02 kimlik | Yerel Supabase Auth, JWT güven kontrolleri, güncel kullanıcı/rol/izin çözümleme, mevcut Auth kimliğini ERP'ye eşleştirme ve kişisel çalışan bağlamı |
| B03 ortak komut | Serializable transaction, sıralı kilitler, sürüm kontrolü, içerik/hedefe bağlı requestId tekrarı, birlikte commit edilen başarı audit'i; ayrı hata/reddetme audit'i |
| B04 stok | Ürün/depo, giriş/çıkış/transfer, ağırlıklı ortalama, bakiye–defter bağı ve bağlantılı manuel ters kayıt |
| B05 ticaret/finans | Müşteri/tedarikçi, satış/satın alma, satın alma kararı, teslimat/mal kabulü, kaynakla bağlı fatura, ödeme dağıtımı ve dengeli muhasebe |
| B06 üretim | Değişmez reçete sürümleri, ihtiyaç/eksik hesabı, stok tüketmeyen plan, gerçek tüketim–sağlam/fire–maliyet–stok/finans tamamlama ve rapor |
| B07 İK | Personel, kişisel izin/hak/çakışma, yetkili karar, incelenmiş mesai ve önceki hesap özetini koruyan demo bordro |
| B08 sürdürülebilirlik | Measured/Estimated/Unknown, sayaç/yakıt hesabı, kaynak ve dağıtım sınırları, tahminin değiştirilmesi, belgeli dönüşüm ve gerekçeli birim başına göstergeler |
| B09 ortak sınır | Rol dashboard'ları, yetkili audit ve `IErpTools` beş tipli okuma adaptörü hazır; iki AI yazması kapalı |
| B10 yerel hazırlık | Gerçek PostgreSQL akış/çakışma/rollback kontrolleri, gerçek Auth, tutarlılık, yedek ve ayrı kopyada geri yükleme |

Normal API üzerinden satın alma taslağı ve kişisel izin talebi çalışır. AI üzerinden `CreatePurchaseDraft` ve `RequestOwnLeave` 27 Kasım'dan beri `erp.ai_proposals` önerisi ve sahibinin ayrı onayıyla tek transaction'da normal servise delege edilir; S09 asistanı 28 Kasım'dan beri bu önerileri kendi araçlarıyla hazırlar. Ayrıntı: [S09 bağlantı sözleşmesi](AI-INTEGRATION.md).

## Gerçek doğrulama sonuçları

- **49/49 başlangıç, API, model, hesaplama, token ve CORS testi geçti.** Son VS Code TRX bitişi: 16 Kasım 2026 13:39:31 +03. Başarısız veya atlanan test yok.
- **16/16 gerçek PostgreSQL entegrasyon testi geçti.** Son VS Code TRX bitişi: 16 Kasım 2026 13:24:07 +03. Başarısız veya atlanan test yok. Ayrı geçici `erp_test_...` veritabanları kullanıldı; çalışma veritabanına iş testi verisi eklenmedi.
- İki test grubunda toplam **65/65 test başarılı**. TRX raporları Git dışındaki `.local/TestResults/backend.trx` ve `postgresql.trx` içindedir.
- F5 ile çalışan gerçek API'ye **dokuz sentetik Supabase hesabıyla** giriş yapıldı; her subject'in beklenen güncel ERP rolüne çözüldüğü doğrulandı. Manager'ın personel ayrıntısına erişimi `403` olarak kontrol edildi. `.local/auth-smoke-state.txt`: `ready:9_roles`. Bu, izole test imzasından ayrı gerçek Auth kontrolüdür.
- Swagger'da bütün backend modülleri ve **Authorize** görüldü. **Try it out > Execute** ile `/health/ready`, **200** ve `status: ready`, `database: ready`, `authentication: ready` döndürdü. 15 Kasım'daki kurulum bekleyen `503` artık güncel sonuç değildir.
- Migration/seed tamamlandı: 41 ERP tablosu, dokuz sentetik hesap, rol/izin kataloğu, demo hesap planı, iki ürün ve iki depo hazır. Başlangıç ticari stoku oluşturulmadı. Gerçek kişi veya dış e-posta daveti kullanılmadı.
- Yerel tutarlılık görevi geçti. PostgreSQL yedeği alındı ve **ayrı veritabanına geri yüklenip tutarlılığı doğrulandı**. Çalışma veritabanının üzerine yazılmadı. `.local/backups/state.txt`: `restore_ready:erp_restore_20261116102728_76979`.

PostgreSQL testleri satış/satın alma → stok/finans → fatura/ödeme, transfer/ters kayıt, eş zamanlı stok çıkışı, rol kaldırıldıktan sonra tekrar istek, finans hatasında ortak rollback, eş zamanlı izin hakkı, üretim maliyeti/enerjisi, enerji değiştirme ve nakliye dağıtımını kapsar. FK/UNIQUE, eski sürüm, DDL ve defter değiştirme izinleri de kontrol edildi. Kayıtlar gönderildikten sonra gerçek PostgreSQL bağlantısı kesilerek stok/komut kayıtlarının birlikte geri alındığı doğrulandı.

Üretim örneğinde parti maliyeti `29.500 / 98 = 301,0204`; mevcut stokla birleşen değer `35.400 / 118 = 300` olarak ayrı doğrulandı. Enerjide `196 / 98 = 2 kWh/adet`, nakliyede `200 × 8 / 100 = 16` tahmini litre ve ortak yolculuğun çift sayılmaması sentetik veriyle kontrol edildi. Bunlar saha ölçümü, AI başarı oranı veya performans garantisi değildir.

## Kullanım ve kalan bağımlılıklar

1. VS Code'da `Erp.code-workspace` dosyasını aç; Docker Desktop açık olsun. Bu bilgisayarda ilk kurulum tamamlandı.
2. **Run and Debug > ERP - Backend > F5** ile başlat. Swagger: `http://127.0.0.1:5080/swagger`.
3. `.local/demo-accounts.json` içindeki sentetik hesapla Swagger'da giriş yap; `accessToken` ile **Authorize** kullan. Adımlar ve görevler [README](../README.md), iş kuralları [backend kullanımı](BACKEND-WORKFLOWS.md) içindedir.

Normal F5 açılışı migration/seed uygulamaz. Beklenen iş kuralı hatalarının HTTP yanıtını durdurmaması için debug profilinde `justMyCode: false` kullanılır; izin/hata denetimleri korunur. Varsayılan build görevi yeniden **Backend: derle** olarak ayarlandı.

Cem'in S09 öneri/onay transaction sözleşmesi ve iki AI yazmasının birlikte testi bekliyor. Arda'nın frontend'i ve Cem'in sohbet/RAG/model uygulaması bu çalışmanın dışındadır. Ortak tam geri yüklemede özel belge/Storage dosyaları ve Auth ayarları ekipçe ayrıca uzlaştırılır; PostgreSQL dump'ı bunların tamamı değildir. Ayrıntı: [yerel veritabanı](LOCAL-DATABASE.md).

## Git durumu ve kapsam denetimi

B00 temeli 7 Kasım'da `f42ad40` commit'i ile `origin/yusuf/backend-b00` dalına gönderilmişti. 16 Kasım itibarıyla backend/Swagger/veritabanı değişiklikleri yereldeydi. 16 Kasım son uzak depo kontrolü HTTPS kimlik doğrulaması eksikliği nedeniyle tamamlanamadı; başkasından yeni push olup olmadığı kesinleştirilemez. Mevcut yerel uzak referansta yalnızca B00 dalı görülüyor.

Değişen dosyalar backend API/DTO/iş servisleri/EF migration/testler, `.vscode`, yerel Supabase/bakım betikleri ve kullanım belgeleridir. React/frontend, S09 tabloları, RAG/embedding/prompt/model bağlantısı, gerçek banka/e-fatura/bordro entegrasyonu veya bulut yayını eklenmedi. Yerel bağlantı bilgileri, demo parolaları, yedekler ve test çıktıları Git dışındadır.

Kapsam kaynağı kullanıcının verdiği `3-a/AGENTS.md` planıdır; yalnızca bu depodaki kopyanın durum kutuları güncellendi. Başvuru SDD/RAD belgeleri ve belge üretim kaynakları değiştirilmedi. Orijinal B00 doğrulaması 16 test, 15 Kasım Swagger eklemesi 20 testti; yukarıdaki 65 test güncel genişletilmiş backend doğrulamasıdır.
