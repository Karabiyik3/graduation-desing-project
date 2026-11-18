# Yusuf Backend ve Veritabanı Çalışma Planı

> **3 Kasım 2026 kullanıcı kararı:** Çalışma deposu `Karabiyik3/graduation-desing-project`. Uygulama yerelde, yalnızca VS Code üzerinden çalıştırılacak. Bulut yayınlama yok. Yerel Supabase ve Docker kullanılacak. Yalnızca Yusuf'un kapsamı geliştirilecek. 16 Kasım 2026: B01–B08 ve B10 backend kontrolleri tamamlandı. B09 dashboard/okuma adaptörleri hazır; iki AI yazması Cem’in S09 öneri/onay transaction sözleşmesini bekliyor. VS Code üzerinden 49/49 bağımsız ve 16/16 PostgreSQL testi, dokuz gerçek yerel Auth rolü, readiness ve ayrı kopyada yedek geri yüklemesi doğrulandı. Ayrıntılar `docs/PROGRESS.md` içinde.

> **18 Kasım 2026:** Arda’nın iki frontend commit’iyle birleştirildi. Fiş liste/detay, malzeme plan maliyeti ve istemci sayfalama alanı hazır. VS Code’da 68/68 test ve mevcut web istemcisi üzerinden iki yerel rol doğrulandı. B09 AI yazmaları S09 onay sözleşmesini bekliyor.

**Sorumlu:** Muhammet Yusuf Coşan — 21COMP1026  
**Proje:** AI Assisted Enterprise Resource Planning System — COMP4912  
**Plan tarihi:** 31 Ekim 2026  
**Teknoloji yönü:** ASP.NET Core / .NET, EF Core, Npgsql ve Supabase PostgreSQL  
**Planın yazıldığı 31 Ekim 2026 tarihindeki başlangıç durumu:** Kaynak çalışma alanında ERP uygulama kodu bulunmuyordu. Bu repodaki B00 başlangıcı 3 Kasım 2026 tarihinde eklendi. `work/` altındaki Python/Java dosyaları belge ve diyagram üretimi içindir. Aşağıdaki kutular 16 Kasım 2026 doğrulamasından sonra güncellendi; açık kutular kalan işleri gösterir.

Bu dosya Yusuf'un kişisel geliştirme kapsamını ve bu klasörde çalışacak kodlama AI'ının sınırlarını tanımlar. Frontend veya AI modülünü geliştirme görevi içermez. Dosyanın bulunması, kendiliğinden kodlamaya başlama talimatı değildir; kullanıcının verdiği geliştirme görevi esas alınır.

## 1. Kodlama AI'ı için kapsam kuralları

1. İşe başlamadan bu dosyayı ve ilgili mevcut kodu oku. Kullanıcının son isteğini aşağıdaki backend görevleriyle eşleştir.
2. Yalnızca Yusuf'un backend/veritabanı kapsamındaki işi uygula. Bir modülün AI tarafından çağrılabilmesi, o AI modülünü geliştirme yetkisi vermez.
3. React ekranı, frontend bileşeni, stil, navigasyon veya frontend paket bağımlılığı oluşturma/değiştirme.
4. RAG, chunking, embedding üretimi, vektör arama algoritması, prompt, sohbet koordinasyonu, model sağlayıcısı bağlantısı, fine-tuning veya AI değerlendirme veri kümesi geliştirme.
5. S09 Knowledge and AI modülüne ait uygulama kodunu, yedi AI servisinin uygulamasını ve dokuz AI tablosunun şemasını kendiliğinden üstlenme. Bunların sahibi Cem'dir.
6. Yusuf'un sorumluluğu olan normal ERP servislerini ve S10 içindeki kontrollü araç adaptörlerini geliştir. AI'dan gelen değerleri güvenilir kabul etme; kimlik, yetki, kayıt sahipliği ve iş kurallarını backend'de tekrar kontrol et.
7. Yeni ERP modülü, üçüncü AI yazma işlemi, ek entegrasyon, mikroservis, mesaj kuyruğu veya farklı teknoloji yığını ekleme. Mevcut kullanım senaryosunun liste/detay sorguları gibi gerekli tamamlayıcıları aynı kapsam içinde ele al.
8. SDD'deki taslak servis tanımları gerçek HTTP uçlarına ayrılabilir; bunu yeni işlev eklemek için kullanma. Paylaşılan bir sözleşmede kırıcı değişiklik gerekiyorsa gerekçesini ve etkisini kullanıcıya açıkla; ilgili kapsam kararı gelmeden o değişikliği uygulama. Bağımsız backend işlerine devam edebilirsin.
9. Kapsam içindeki rutin uygulama tercihleri için sürekli onay isteme. Kapsam dışı bir ihtiyaçta eksik sözleşmeyi veya bağımlılığı belirt; çözmek için diğer kişinin kodunu yazmaya geçme.
10. Başkasının değişikliklerini geri alma. `outputs/` ve `work/` altındaki RAD, SDD, mockup, VPP, Gantt ve belge üretim kaynaklarını geliştirme bahanesiyle değiştirme.
11. Gizli anahtar, parola veya bağlantı bilgisini koda, Git'e, örnek veriye ya da loga yazma. Yerel/örnek yapılandırma ile gerçek ortamı ayır.
12. Gerçek kullanıcı hesabı oluşturma, bulut hizmeti satın alma, dış sisteme veri gönderme, canlı ortama yayınlama veya veri silen migration çalıştırma bu planın otomatik yetkisi değildir. Bu tür işlemler kullanıcının açık talimatına bağlıdır. Yerel kod ve örnek yapılandırma hazırlığına devam et.
13. Kontrol kutusunu yalnızca görev gerçekten uygulanıp ilgili doğrulama yapıldıktan sonra işaretle. Çalıştırılamayan testi başarılı yazma; yapılmamış performans/AI/enerji ölçümü uydurma.
14. Her değişiklik grubunun sonunda kapsam denetimini yap ve sonuç raporunda değişen dosyaları, doğrulamayı ve kalan bağımlılıkları belirt.

**Talimat önceliği:** Kullanıcının açık yeni talimatı bu planı güncelleyebilir. Teknik bir engel, kapsamı sessizce genişletme yetkisi değildir. Bu dosyayı okuyarak çalışan AI'ın bu sınırları koruması beklenir; başka bir araç dosyayı otomatik okumuyorsa başlangıç talimatında okunması istenmelidir.

## 2. Sorumluluk sınırı

| Alan | Yusuf'un yapacağı | Sınır |
|---|---|---|
| S02 Kimlik ve erişim | Auth token doğrulama, ERP rol/yetki denetimi, kullanıcı eşleştirme | Giriş ekranını veya kendi parola sistemini yazma |
| S03 Ticari süreçler | Müşteri/tedarikçi, sipariş, satın alma kararı, teslimat ve mal kabulü | Ekran geliştirme ve gerçek ticari entegrasyon ekleme |
| S04 Stok | Ürün/depo, hareketler, bakiyeler, değerleme | Yeni depo otomasyon donanımı entegrasyonu ekleme |
| S05 Finans | Demo fatura, ödeme dağıtımı, dengeli muhasebe ve raporlar | Gerçek e-fatura, banka transferi ve resmî bildirim yok |
| S06 Üretim | Tek seviyeli reçete, üretim emri, tüketim, fire ve maliyet | Çok seviyeli üretim ağacı veya yeni planlama algoritması ekleme |
| S07 İK | Personel, kişisel izin, izin kararı, mesai ve örnek bordro | Resmî bordro/ödeme entegrasyonu yok |
| S08 Sürdürülebilirlik | Enerji/nakliye girdileri, dağıtımlar ve hesaplanan göstergeler | Sensör/IoT, tahmin modeli veya kanıtlanmamış tasarruf iddiası yok |
| S10 Ortak altyapı | API, transaction, audit, idempotency, dashboard ve kontrollü ERP araç adaptörleri | AI sohbetini veya model koordinasyonunu yazma |

**S01 Web Client Arda'nın, S09 Knowledge and AI Cem'in alanıdır.** Bu bilgi yalnızca sınırı belirtir; onların görevleri Yusuf'un yapılacaklar listesine dahil değildir. Entegrasyon, test ve dokümantasyonda ekip ortak sorumluluğu devam eder.

### Dosya sınırı

- Uygulama henüz yoksa başlangıç geliştirme kökü olarak `backend/` kullanılabilir. Buradaki yollar öneridir; var olan bir backend yapısı sonradan sağlanırsa önce onu incele.
- Yusuf'un izinli değişiklikleri backend API, ortak DTO/arayüz sözleşmeleri, S02–S08/S10 servisleri, ilgili veritabanı migration'ları, backend testleri ve yerel çalıştırma belgeleridir.
- `frontend/`, React kaynakları, mockup kaynakları ve Cem'in AI klasörleri kapsam dışıdır.
- Cem'in kodu aynı .NET solution içinde bulunsa bile AI klasörü kapsam dışı kalır. `backend/` altında olması tek başına değişiklik yetkisi değildir.
- Ortak host/DI kaydına gereken dar entegrasyon yapılabilir; bu işlem Cem'in modül uygulamasını veya model bağımlılıklarını üstlenmeye dönüşmemelidir.
- Başka bir repoda çalışılacaksa bu dosyayı o reponun köküne taşı/kopyala veya başlangıç talimatında açıkça okut. Bu klasörde bulunması başka repo için otomatik okuma sağlamaz.

## 3. Teknik temel ve değişmeyecek iş kuralları

- Genel amaçlı ERP; tek şirket ve birden fazla depo. Sektöre özel yeni iş akışı ekleme.
- Bir .NET host içinde modüller; modüller arası ortak arayüz/DTO sözleşmeleri. Başlangıç mimarisi modular monolith.
- ERP iş verisine erişim .NET üzerinden yapılır. Frontend'e doğrudan ERP tablosu yazma yolu açma.
- Supabase Auth kimliği doğrular; ERP rol ve izinleri güncel `app_users`/rol eşleştirmelerinden alınır. Client metadata veya model cevabı yetki kaynağı değildir.
- PostgreSQL için EF Core/Npgsql kullan. Sürüm numaraları henüz kesinleştirilmedi; uygulamaya başlarken mevcut SDK'yı ve resmî uyumluluk bilgilerini kontrol ederek uyumlu sürümleri sabitle.
- Para hesabında `decimal`; para alanlarında iki, miktar/ara maliyet alanlarında tasarımdaki dört basamaklı hassasiyet. Demo vergi ve bordro parametrelerini gerçek mevzuat garantisi gibi sunma.
- Teslimat, mal kabulü ve üretim tamamlama; ilgili stok, finans, işlem sonucu ve başarı audit kaydıyla tek transaction içinde tamamlanır. Alt servis bağımsız commit yapmaz.
- Kesinleşmiş stok/muhasebe geçmişi doğrudan düzenlenmez veya silinmez; bağlantılı düzeltme/ters kayıt kullanılır.
- Düzenlenebilir kayıtlarda sürüm kontrolü; kritik bakiyelerde sabit sırayla kısa süreli satır kilitleri kullanılır.
- Kritik komutlarda `requestId` ve içerik bağı vardır. Aynı isteğin tekrarı ek iş etkisi oluşturmaz; aynı kimlikle farklı içerik çakışmadır.
- Kullanıcı onayı veya model cevabı beklenirken veritabanı transaction'ı açık tutulmaz.
- Eksik enerji verisi sıfır değildir. `Measured`, `Estimated`, `Unknown` ayrımı, kaynak ve birim bilgisi korunur.
- Sayısal AI başarı eşiği, gecikme hedefi, hosting kapasitesi veya bitiş tarihi bu planda icat edilmez.

## 4. Önerilen çalışma sırası ve Yusuf'un yapılacakları

Takvim veya hafta taahhüdü yoktur. Sıra, teknik bağımlılıkları gösterir. Kullanıcının verdiği işi küçük ve doğrulanabilir adımlarla uygula; bu listeyi tek değişiklikte bütün sistemi üretme talimatı olarak yorumlama.

### B00 — Başlangıç ve API sözleşmeleri

- [x] Mevcut kod/SDK durumunu incele; belge üretim kodlarını ERP koduyla karıştırma.
- [x] .NET backend iskeleti, modül sınırları ve bağımlılık yönlerini oluştur.
- [x] Yapılandırma doğrulaması, merkezi hata cevabı ve correlation ID ekle.
- [x] OpenAPI ve ortak DTO ilkelerini tanımla; ORM entity'lerini doğrudan dışarı döndürme.
- [x] Listeleme için filtre/sayfalama ve tarih/saat kurallarını belirle.
- [x] Yerel çalıştırma ve örnek yapılandırmayı belgele; dosyalara gerçek secret koyma.

**Doğrulama:** Backend derlenir/başlatılır; eksik zorunlu ayar güvenli bir hata verir. Henüz tamamlanmayan modül için sahte başarı veya örnek cevabı gerçek veri gibi sunma.

### B01 — Veritabanı altyapısı ve temel tanımlar

- [x] Özel ERP şeması, EF Core modelleri ve sürümlü migration düzenini oluştur.
- [x] UUID, FK, UNIQUE, gerekli satır kısıtları ve sürüm alanlarını uygula.
- [x] Kullanıcı/rol, ürün/depo ve hesap tanımları gibi bağımlılıkları önce oluştur; modül tablolarını aşağıdaki adımlarda ekle.
- [x] Migration hesabı ile sınırlı runtime veritabanı hesabını ayır.
- [x] Başlangıç tasarımına uygun şekilde ERP şemasını Supabase Data API'den kapalı tut; tarayıcı rollerine ERP tablo erişimi verme.
- [x] Yalnızca sentetik veriyle, açıkça çalıştırılan seed düzeni oluştur. Her açılışta hesap/veri üretme.

**Doğrulama:** İzole geliştirme ortamına sıfırdan kurulum yapılır; referans ve benzersizlik kuralları kontrol edilir. Gerçek veriye bağlı yıkıcı komut çalıştırılmaz.

### B02 — Kimlik ve yetkilendirme

- [x] Supabase kullanıcı JWT'sinin imza, issuer, audience ve süre kontrollerini uygula; güvenilen anahtar yapılandırmasını doğrula.
- [x] `app_users`, roller ve izinlerden güncel actor bağlamını çözümle.
- [x] Pasif/eşleştirilmemiş kullanıcıyı ve izin verilmeyen işlemi reddet.
- [x] Kullanıcı/rol yönetimi ile Auth kimliği eşleştirme servislerini oluştur.
- [x] Kimlik oluşturma ve ERP eşleştirmesinin ayrı hata durumlarını ele al; geçmişte referans verilen kullanıcıyı silme.
- [x] Çalışanın kişisel işlemlerinde employee ID'yi doğrulanmış kullanıcıdan çıkar; istemcinin gönderdiği başka kimliği kabul etme.

**Doğrulama:** Geçersiz token, kaldırılan rol, pasif kullanıcı, başka çalışana erişim ve doğrudan API çağrısı ile yetki aşımı kontrol edilir. Testler yalnızca menünün gizlenmesine dayanmaz.

### B03 — Ortak komut altyapısı

- [x] Paylaşılan transaction/unit of work ve çağıranın sahip olduğu commit sınırını oluştur.
- [x] `command_requests` üzerinden actor + işlem + requestId + içerik bağı ve önceki sonuç çözümlemesini uygula.
- [x] Sürüm çakışması, bakiye kilitleme ve sabit kilit sırası yaklaşımını oluştur.
- [x] `audit_events` ile başarılı işlem, reddetme ve hata kayıtlarını ayır; secret ve gereksiz kişisel veriyi loglama.
- [x] Beklenmeyen hatada rollback, güvenli hata cevabı ve correlation ID üret.

**Doğrulama:** Tekrarlanan istek ikinci iş kaydı oluşturmaz; farklı içerikle aynı kimlik reddedilir. Transaction ortasında hata verilince iş kayıtları birlikte geri alınır.

### B04 — Ürün, depo ve stok

- [x] Ürün/depo tanımı, gerekli liste/detay sorguları ve pasifleştirmeyi uygula.
- [x] Stok giriş/çıkış ve iki tarafı birlikte kaydedilen depo transferini uygula.
- [x] Hareket defteri ile güncel bakiye/maliyet görünümünü birlikte güncelle.
- [x] Ağırlıklı ortalama değerleme, yeniden sipariş eşiği ve yetkili stok sorgularını uygula.
- [x] Negatif stok, mükerrer hareket ve eksik transferi reddet.

**Doğrulama:** Stok yetersizliği, eş zamanlı çıkış, transferde miktar/değer korunumu ve defter-bakiye mutabakatı değerlendirilir.

### B05 — Finans çekirdeği ve ticari süreçler

- [x] Hesap planı, dengeli muhasebe fişi, kaynak referansı ve ters kayıt servisini oluştur.
- [x] Müşteri/tedarikçi ve satış/satın alma siparişlerini uygula.
- [x] Satın alma taslağı → onaya gönderme → yetkili karar akışını uygula.
- [x] Teslimatı sipariş, stok ve maliyet kaydıyla tek transaction içinde bağla.
- [x] Onaylı satın alma için mal kabulünü stok ve ilgili finans kaydıyla bağla.
- [x] Fatura, satır bazlı demo hesaplama ve bağlı muhasebe kaydını uygula.
- [x] Ödeme/tahsilat, faturalara dağıtım, kalan tutar ve yetkili finans raporlarını uygula.
- [x] Fazla teslim/mal kabulü, fazla ödeme dağıtımı ve dengesiz muhasebe kaydını reddet.

**Doğrulama:** Sipariş oluşturmak fiziksel stok düşürmez. Teslimat/mal kabulü yarıda kalırsa hiçbir parça tek başına kesinleşmez. Tekrar istek ve eş zamanlı ödeme sınırları kontrol edilir.

### B06 — Üretim

- [x] Tek seviyeli reçete ve bileşenlerini, kullanılan reçetenin sürümünü koruyarak uygula.
- [x] Üretim emri, planlanan malzeme ihtiyacı ve görünür eksikleri hesapla.
- [x] Planlama sırasında fiziksel stok tüketme.
- [x] Tamamlamada gerçek tüketim, sağlam/reddedilen çıktı, maliyet, stok ve finans etkilerini birlikte kaydet.
- [x] Planlanan/gerçek tüketim ve fire raporlarını üret.

**Doğrulama:** Eksik stok veya tutarsız çıktı reddedilir. Tamamlama iki kez kayıt oluşturmaz. SDD'nin örnek maliyet hesabında parti maliyeti ile mevcut stok ortalaması birbirine karıştırılmaz.

### B07 — İnsan kaynakları

- [x] Sentetik personel kayıtları ve erişimi sınırlı DTO'ları oluştur.
- [x] Kişisel izin talebi, çakışma/hak kontrolü ve yetkili onay/reddetmeyi uygula.
- [x] İzin hakkını talep anında azaltma; onaylı kullanımdan türet.
- [x] Çalışma/mesai kayıtları ve açıklanabilir demo bordro taslağını uygula.
- [x] Ücret ve diğer İK alanlarını yetkisiz yanıtlardan çıkar.

**Doğrulama:** Başkasının adına talep, eş zamanlı izin hakkı kullanımı, yetkisiz ücret erişimi ve eksik bordro girdileri kontrol edilir. Resmî bordro veya ödeme entegrasyonu eklenmez.

### B08 — Enerji ve nakliye

- [x] Tüketim, kaynak, dönem, birim ve Measured/Estimated/Unknown durumunu sakla.
- [x] Uyumlu sayaç farkı ve mesafe × litre/100 km hesaplarını backend'de uygula.
- [x] Enerjiyi üretim/depo/taşıma kaydına; tek yolculuğu uygun sevkiyatlara kontrollü dağıt.
- [x] Kaynak miktarını aşan dağıtımı ve ana toplam + alt dağıtımların çift sayımını engelle.
- [x] Gerçek kayıt tahminin yerini aldığında geçmiş bağı koru; ikisini aktif toplamda birlikte sayma.
- [x] Belgelenmiş katsayı olmadan litre ile kWh'yi toplama/dönüştürme.
- [x] Geçerli çıktı/sevkiyat miktarıyla birim başına gösterge üret; eksikte nedenli “hesaplanamadı” sonucu döndür.

**Doğrulama:** 196/98 = 2 kWh/adet ve 200 × 8/100 = 16 tahmini litre örneklerini sentetik veriyle doğrula. Sıfır/eksik payda, birim uyuşmazlığı, tahminin değiştirilmesi ve ortak yolculuk dağıtımını kontrol et. Bunları gerçek saha sonucu olarak raporlama.

### B09 — Dashboard ve Cem'e sunulacak backend sınırı

- [x] Rol bazlı dashboard özetleri ve yetkili audit sorgularını oluştur.
- [x] `IErpTools` için sabit, tipli işleyici sözleşmeleri ve backend adaptörleri sun: stok, malzeme ihtiyacı, izin verilen finans özeti, kişisel izin bağlamı, enerji göstergeleri.
- [x] Araç adaptörlerini mevcut ERP servislerine bağla; ayrı bir AI muhasebe/stok yazma yolu oluşturma.
- [ ] Yalnızca `CreatePurchaseDraft` ve `RequestOwnLeave` için normal iş servislerini kullanan kontrollü yürütme sınırını sağla.
- [ ] Çağrıda güncel kullanıcı yetkisi, kişisel kayıt sahipliği, gerekli sürüm ve idempotency denetimini koru. Normal satın alma onayını atlama.
- [ ] AI yolundaki yazma için S09 ile sunucuda doğrulanmış öneri/onay ve kaynak sürümü bağlamını ortak transaction sözleşmesine bağla. Modelden/istemciden gelen `confirmed=true` yeterli değildir. Bu sözleşme hazır değilse AI yazmasını tamamlanmış gösterme veya onayı atlayan geçici yol açma.
- [x] Dönen veriye kaynak kimliği, sorgu zamanı ve uygun olduğunda hesap yöntemi ekle.
- [x] Modelden gelen SQL, tablo/metot adı, kod veya kullanıcı rolü beyanını çalıştırma.
- [x] Arda ve Cem'in bağlanabilmesi için sözleşmeleri ve örnek istek/cevapları belgele; eksik bağımlılıkları not et.

**16 Kasım durumu:** Beş okuma adaptörü, dashboard ve audit hazır. Yukarıdaki üç açık kutu iki AI yazma metodunun S09 entegrasyonunu kapsar; metotlar şu anda `503 ai_confirmation_contract_pending` döndürür. Normal ERP satın alma taslağı ve kişisel izin servisleri çalışır.

**Cem'e ait sınır:** Sohbet, RAG, model çağrısı, belge/sürüm/kaynak yönetimi, AI önerisini saklama ve öneri onay akışının S09 koordinasyonu bu adıma dahil değildir. Ortak transaction ve güven sınırı sözleşmesi netleşmeden onların uygulamasını yazma. AI modülü gelmediğinde bu bağımlılığı açık bırak; çalışıyormuş gibi sahte AI sonucu üretme.

**Doğrulama:** Backend araç adaptörlerini doğrulanmış actor ve sentetik iş verisiyle sınayabilirsin. Bu, LLM veya RAG geliştirme/evaluasyonu değildir. Yetkisiz araç/işlem, başka çalışan kimliği ve üçüncü yazma eylemi reddedilir.

### B10 — Backend entegrasyonu ve çalıştırma hazırlığı

- [x] Modüller arası satış → teslimat → stok/finans ve satın alma → mal kabulü → fatura/ödeme akışlarını doğrula.
- [x] Üretim → stok/finans ve üretim/nakliye → enerji raporu bağlantılarını doğrula.
- [x] İzole PostgreSQL ortamında transaction, kilit, FK ve eş zamanlılık davranışları için anlamlı entegrasyon kontrolleri yap.
- [x] İşleme sonradan ulaşan tekrar istek, kayıt sürümü değişikliği ve yetki kaldırılmasını doğrula.
- [x] Başlangıç/kapanış, veritabanı hatası ve bağlantı kesilmesinde yanlış başarı verilmemesini ele al.
- [x] Yerel kurulum, migration/seed çalıştırma ve yedek/geri yükleme adımlarını backend açısından belgele.
- [x] Yedeklemede veritabanının özel belge dosyaları ve yönetilen Auth ayarlarının tamamı olmadığını belirt; ortak geri yüklemede ekip bağımlılıklarını kaydet.
- [x] Yalnızca gerçekten ölçülen backend davranışlarını raporla; çalıştırılamayan veya entegrasyon bekleyen kontrolleri açık bırak.

## 5. Yusuf'un tablo kapsamı

SDD'deki 50 tablonun **41'i** Yusuf'un ERP/backend alanlarına, dokuzu S09'a aittir. Sayılar tasarım envanteridir; mevcut migration veya tamamlanma sonucu değildir.

| Alan | Yusuf'un sahip olduğu tablolar |
|---|---|
| Kimlik — 5 | `app_users`, `roles`, `permissions`, `user_roles`, `role_permissions` |
| Ticari — 8 | `business_partners`, `orders`, `order_lines`, `purchase_decisions`, `deliveries`, `delivery_lines`, `receipts`, `receipt_lines` |
| Stok — 5 | `products`, `warehouses`, `stock_movements`, `stock_lines`, `stock_balances` |
| Finans — 7 | `accounts`, `journal_entries`, `journal_lines`, `invoices`, `invoice_lines`, `payments`, `allocations` |
| Üretim — 4 | `boms`, `bom_components`, `production_orders`, `production_consumption` |
| İK — 5 | `employees`, `leave_requests`, `leave_decisions`, `time_entries`, `payroll_drafts` |
| Enerji — 5 | `transport_legs`, `transport_shares`, `energy_factors`, `energy_observations`, `energy_allocations` |
| Ortak altyapı — 2 | `command_requests`, `audit_events` |

Yönetilen `auth.users` tablosunu yeniden oluşturma. `app_users` bu kimlikle eşleştirilir. Cem'in tabloları, pgvector modeli ve özel belge depolamasına ilişkin ortak altyapı ihtiyacı çıkarsa yalnızca kararlaştırılmış altyapı/sözleşme değişikliğini ele al; AI veri modelini veya işlevlerini kendiliğinden tasarlayıp uygulama.

## 6. Yusuf'un servis envanteri

SDD'de Yusuf'un alanına ait **30 servis tanımı** vardır. Bir tanım birden fazla HTTP ucuna ayrılabilir; bu sayı tam olarak 30 endpoint yazılacağı anlamına gelmez. DTO'lar ve gerçek rota ayrıntıları uygulama sırasında sözleşmeyle netleştirilir.

| Kod | İşlem |
|---|---|
| AC01 | `ResolveActor` — güncel kullanıcı/yetki bağlamı |
| AC02 | `ChangeRoles` — rol ve hesap durumu |
| AC03 | `ProvisionAccount` — yönetilen kimliği ERP hesabıyla eşleştirme |
| CO01 | `SavePartner` — müşteri/tedarikçi |
| CO02 | `SaveOrder` — satış/satın alma siparişi |
| CO03 | `SubmitPurchase` — satın almayı onaya gönderme |
| CO04 | `DecidePurchase` — yetkili satın alma kararı |
| CO05 | `Deliver` — teslimat |
| CO06 | `Receive` — mal kabulü |
| IN01 | `SaveProductOrWarehouse` — ürün/depo tanımı |
| IN02 | `ApplyMovement` — stok hareketi |
| IN03 | `GetAvailability` — stok durumu |
| FI01 | `PostInvoice` — demo fatura ve muhasebe kaydı |
| FI02 | `AllocatePayment` — ödeme ve fatura dağıtımı |
| FI03 | `PostOrReverseJournal` — muhasebe fişi/ters kayıt |
| FI04 | `GetFinancialReport` — yetkili finans raporu |
| PR01 | `SaveRecipe` — tek seviyeli reçete |
| PR02 | `GetRequirementsAndPlan` — ihtiyaç ve üretim planı |
| PR03 | `CompleteBatch` — üretim tamamlama |
| PR04 | `GetResourceReport` — tüketim/fire raporu |
| HR01 | `SaveEmployee` — personel |
| HR02 | `RequestOwnLeave` — kişinin kendi izin talebi |
| HR03 | `DecideLeave` — yetkili izin kararı |
| HR04 | `ReviewTime` — çalışma/mesai |
| HR05 | `CalculatePayrollDraft` — örnek bordro taslağı |
| EN01 | `RecordElectricity` — elektrik tüketimi |
| EN02 | `RecordTransport` — taşıma/yakıt kaydı |
| EN03 | `GetIndicators` — enerji göstergeleri |
| PL01 | `GetDashboard` — yetkili özetler |
| PL02 | `ReadAudit` — işlem geçmişi |

`Authorize`, `GetValuation`, `PostSourceJournal`, `AllocateEnergy`, unit of work ve tipli araç adaptörleri de Yusuf'un iç backend sözleşmeleridir. **AI01–AI07 bu envantere dahil değildir.**

## 7. Her değişiklik için tamamlanma ve kapsam kontrolü

Bir görev ancak ilgili davranış uygulanmış, gerekli backend doğrulaması yapılmış ve kalan bağımlılıklar açıkça belirtilmişse tamamlandı olarak işaretlenir. Yalnızca kodun derlenmesi, stok/muhasebe transaction'ının doğru çalıştığını kanıtlamaz.

Kodlama AI'ı her iş grubunun sonunda şunları kontrol eder:

- [ ] Değişen bütün uygulama dosyaları Yusuf'un S02–S08/S10 veya izinli ortak backend alanında mı?
- [ ] React/frontend, S09, RAG, embedding, prompt veya model sağlayıcısı koduna dokunulmadı mı?
- [ ] Görevle ilgisiz özellik, entegrasyon veya mimari eklenmedi mi?
- [ ] Güncel actor/yetki, kayıt sahipliği ve hassas alan filtreleri korunuyor mu?
- [ ] İlgili işlemde transaction, sürüm, stok/para/enerji bütünlüğü ve tekrar istek davranışı doğrulandı mı?
- [ ] Gerekli build/test/yerel doğrulamalar gerçekten çalıştırıldı mı; çalışmayanlar belirtilmiş mi?
- [ ] Mevcut belge çıktıları, ekip arkadaşının işi ve secret'lar korunmuş mu?
- [ ] Yapılanlar, değişen dosyalar, doğrulama sonucu ve entegrasyon bekleyenler kısa biçimde raporlandı mı?

**Kapsam dışı dosya veya iş fark edilirse:** Değişikliği genişletme. AI'ın bu görevde oluşturduğu kendi kapsam dışı değişikliğini güvenli biçimde düzelt; kullanıcı/başkası tarafından yazılmış içeriği geri alma. Ardından yalnızca yetkili backend işine devam et veya gerekli kapsam kararını açıkla.

## 8. AI'a verilecek başlangıç talimatı

> Önce AGENTS.md dosyasını ve mevcut kodu oku. Yalnızca Yusuf'un backend/veritabanı kapsamındaki şu işi uygula: [görev veya B kodu]. Dokunacağın dosyaları ve bağımlılıkları kısa biçimde belirt, sonra işi gerçekleştir. Frontend veya S09/AI uygulamasına geçme. İş sonunda gerçek doğrulama sonuçlarını ve kapsam kontrolünü raporla. Yapılmamış görevi tamamlandı işaretleme.

## 9. Başvuru belgeleri

- SDD v1.0 Draft, 23 Ekim 2026: `outputs/SDD_21COMP1026_21SOFT1025_22soft1054.pdf`.
- RAD v1.2, 18 Ekim 2026: `outputs/RAD_21COMP1026_21SOFT1025_22soft1054.pdf`.
- İlgili SDD konuları: mimari/modüller sayfa 5–18; çalışma ortamı 18–20; veri modeli 20–37; yetki 37–39; transaction/eş zamanlılık 40–44; hata durumları 45–46; servisler 46–55; gereksinim bağlantıları 55–57.

Bu dosya mevcut SDD'yi değiştirmez. Paylaşılan tasarımla çelişen bir geliştirme ihtiyacı doğarsa farkı kaydet; kendi başına RAD/SDD kapsamını yeniden yazma.
