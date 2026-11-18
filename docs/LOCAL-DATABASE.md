# Yerel veritabanı ve çalıştırma

## Kurulum ve ayarlar

Uygulama, test, CLI ve veritabanı işlemleri VS Code görevlerinden yürütülür. SDK `global.json` ile sabittir. EF Core 10.0.14 ve Npgsql EF sağlayıcısı 10.0.3 kullanılır.

`Yerel: ilk kurulum`, CLI hazırlama, Docker'da yerel Supabase başlatma, gerçek bağlantı/anahtarları okuma, migration, sentetik seed ve tutarlılık kontrolü yapar. Tekrar çalıştırmak iş verisini resetlemez. Normal F5 açılışı migration/seed yapmaz. Docker motoru önceden açık olmalıdır.

Supabase config'inde PostgreSQL 17 ve Auth açıktır. Data API/PostgREST, Studio, Storage, Realtime, SMTP, Analytics ve Edge Runtime kapalıdır. Auth için yerel gateway kullanılır. `erp` şeması Data API'ye açılmaz; PUBLIC, anon ve authenticated rollerinin ERP erişimi kaldırılır.

Mac'te Docker Desktop **Localhost by default** ayarı gerekir. Başlatma betiği gerçek dinleyicileri de kontrol eder; wildcard bağlantıda Supabase'i veri silmeden durdurur. API `127.0.0.1:5080`, gateway `54321`, PostgreSQL `54322` olarak ayarlanmıştır.

`Veritabani: yerel ayarlari hazirla`, CLI status bilgisini bellekte okuyup şu özel dosyaları oluşturur; anahtar/parola terminale yazılmaz:

- `backend/src/YusufErp.Api/appsettings.Local.json`: runtime bağlantısı, Auth issuer/audience/JWKS veya yerel legacy imza anahtarı, sunucu Auth anahtarları.
- `.local/database-admin.json`: yalnızca bakım/test görevlerinin yüklediği migration bağlantısı. Normal API bu dosyayı yüklemez.

Dosyalar Git dışındadır ve macOS'ta yalnızca kullanıcı tarafından okunabilir/yazılabilir. Zorunlu servis adı örnek appsettings dosyasındadır. Eksik kurulum ERP başarısı olarak sunulmaz.

JWT doğrulaması imza, sabit algoritma listesi, issuer, audience, süre, yönetilen kullanıcı rolü ve UUID subject kontrolünü içerir. Asimetrik anahtarlar açıkça yapılandırılmış JWKS adresinden sınırlı yenileme/cache ile okunur; OIDC keşif adresi varsayılmaz. HS256 anahtar yalnızca Development ve loopback issuer için kabul edilir. Uzak PostgreSQL bağlantısı VerifyFull gerektirir.

## Şema ve hesaplar

İlk EF migration'ı 41 ERP tablosunu, FK/UNIQUE/CHECK kısıtlarını, sürümleri ve indeksleri oluşturur. Yönetilen `auth.users` yeniden oluşturulmaz; `app_users.id` ona FK ile bağlıdır. S09 tabloları yoktur.

Migration ve API hesapları ayrıdır. Yerel yönetim hesabı şemayı değiştirir. `erp_runtime` için superuser, BYPASSRLS, CREATEDB, CREATEROLE ve kalıtımın kapalı olduğu doğrulanır; DDL verilmez. Hareket/muhasebe geçmişinde UPDATE/DELETE izni yoktur, trigger da değişikliği reddeder. Rol/izin kataloğu runtime için okunur; kullanıcı-rol eşleştirmesi uygulamanın yönetim yetkisiyle değişir.

İlk migration'ı tekrar üretme görevi normal açılışın parçası değildir. Şema güncellemesinde yeni isimli EF migration hazırlanıp incelenir. Uygulama için **Veritabani: migration uygula** seçilir. Veri silen downgrade/reset görevi sağlanmadı.

## Sentetik seed

**Veritabani: sentetik demo hazirla** açıkça çalıştırılır. Dokuz rol, açık izin eşleştirmeleri, demo hesap planı, iki ürün ve iki depo hazırlanır. Başlangıç stoku veya gerçek ticari kayıt üretilmez.

Yalnızca yerel Auth'ta `@yusuf-erp.invalid` hesapları oluşturulur. Rastgele parolalar uygulamanın kullanıcı tablosuna yazılmaz. Giriş bilgileri özel `.local/demo-accounts.json` dosyasında korunur. Dosya kaybolurken Auth kimlikleri kalırsa seed parola dayatmaz; kontrollü hata verir ve yönetici uzlaştırması gerekir. Başarısız ERP eşleştirmesi Auth kimliğine ERP erişimi vermez.

`POST /api/v1/users`, mevcut Auth subject'ini eşleştirme transaction'ından önce sağlayıcıdan doğrular. Kendi parola deposu veya gerçek kişilere otomatik davet oluşturulmaz. Geçmişte kullanılan kullanıcılar silinmez, pasifleştirilir.

## Test ayrımı

**Backend: dogrula**, veritabanından bağımsız API, token reddetme, model, hata ve hesaplama testleridir; bunlar PostgreSQL transaction kanıtı değildir.

**Backend: PostgreSQL entegrasyon testleri**, ayrı `erp_test_<rastgele UUID>` veritabanları açar, migration uygular ve gerçek runtime SQL hesabıyla çalışır. İzole veritabanındaki `auth.users` yalnızca test FK kimlikleri içindir; ürün kodunda alternatif Auth değildir. İmza anahtarı da izole test host'una özeldir. Çalışma veritabanına test verisi eklenmez. Test yalnızca kendi geçici veritabanını sonunda kaldırır.

Gerçek yerel Auth ve JWT/rol eşleştirmesi ayrıca F5 ile çalışan API üzerinde **Backend: yerel Auth dogrula** ile kontrol edilir. Bu görev token/parola yazdırmaz. Gerçek sonuçlar `docs/PROGRESS.md` içindedir; atlanan test başarılı sayılmaz.

## Yedek ve geri yükleme

**Veritabani: yerel yedek al**, yerel PostgreSQL'i custom-format dump olarak özel izinlerle `.local/backups` altında saklar. Yedek sentetik Auth kayıtları/kimlik bilgileri içerebilir; paylaşılmaz.

**Veritabani: yedegi ayri veritabaninda dogrula**, son yedeği yeni `erp_restore_<zaman>_<işlem>` veritabanına açar. Çalışma veritabanı üzerine yazılmaz/silinmez. Stok, muhasebe, ödeme ve enerji kontrolü uygulanır; inceleme kopyası korunur. Auth'un çalışma bağlantısı bu kopyaya yönlendirilmez.

PostgreSQL yedeği Cem'in özel belge/Storage dosyaları veya yönetilen Auth ayarlarının tamamı değildir. Ortak geri yüklemede S09 dosyaları/hash'leri, Auth yapılandırması ve kullanıcı subject'leri ekipçe uzlaştırılır. Tek veritabanı dump'ı bütün uygulama yedeği veya kurtarma süresi garantisi sayılmaz.
