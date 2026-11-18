# Yusuf Backend To Do

Bu liste `graduation-desing-project/AGENTS.md` kapsamına göre yalnızca Yusuf’un backend/veritabanı ve izinli ortak sözleşme işlerini içerir. UI kimlikleri mockup ile ekran/backend eşlemesi içindir; React ekranı geliştirme görevi değildir. S09 AI uygulaması bu listeye dahil değildir.

## Durum özeti

- [x] **B00 — Başlangıç:** AGENTS.md’de kayıtlı backend iskeleti, ortak API ilkeleri ve yerel çalıştırma hazırlığı. Belirtilen doğrulama: derleme, 16/16 test, VS Code F5.
- [ ] **B01–B10:** Henüz tamamlanmadı; her adım aşağıdaki kapsam ve doğrulama kurallarına göre ele alınır.

## B01 — Veritabanı altyapısı ve temel tanımlar

- [ ] Özel ERP şeması ve EF Core/Npgsql model/migration düzenini oluştur.
- [ ] UUID, FK, UNIQUE, gerekli satır kısıtları ve sürüm alanlarını uygula.
- [ ] Bağımlılık sırasına göre kullanıcı/rol, ürün/depo ve hesap temel tablolarını oluştur.
- [ ] Migration hesabı ile sınırlı runtime DB hesabını ayır.
- [ ] ERP şemasını Supabase Data API’den kapalı tut; tarayıcı rollerine doğrudan ERP tablo yazımı açma.
- [ ] Yalnızca sentetik veriyle, açıkça çalıştırılan ve tekrar güvenli seed düzeni kur; her uygulama açılışında demo hesap/veri üretme.
- [ ] İzole geliştirme ortamına sıfırdan kurulum ve constraint doğrulaması yap; gerçek veriye bağlı yıkıcı migration çalıştırma.

## B02 — Kimlik ve yetkilendirme (UI01, UI03, UI19, UI39)

- [ ] Supabase JWT imza, issuer, audience ve süre doğrulamasını uygula; güvenilen anahtar ayarlarını doğrula.
- [ ] Güncel `app_users`, roller ve izinlerden actor bağlamını çözümle; istemci metadata’sını yetki kaynağı kabul etme.
- [ ] Pasif/eşleştirilmemiş kullanıcıyı ve yetkisiz eylemi reddet.
- [ ] Kullanıcı/rol yönetimi ve Auth kimliği eşleştirme backend servislerini oluştur.
- [ ] Kullanıcı silme yerine pasifleştirme ve geçmiş FK ilişkilerini koruma davranışını uygula.
- [ ] Kişisel İK işlemlerinde employee ID’yi doğrulanmış actor’dan çıkar; istemciden başka çalışan kimliğini kabul etme.
- [ ] Yetkisiz API çağrısı, kaldırılmış rol, pasif kullanıcı, başka çalışanın kaydı ve yetki değişimi senaryolarını doğrula.

## B03 — Ortak komut, transaction, idempotency ve audit

- [ ] Çağıranın sahip olduğu unit of work/transaction sınırını kur; alt servislerde bağımsız commit kullanma.
- [ ] `command_requests` üzerinden actor + action + requestId + payload hash ve özgün sonuç çözümlemesini uygula.
- [ ] Aynı requestId ile aynı içerikte önceki sonucu döndür; farklı içerikte çakışma üret.
- [ ] Düzenlenebilir kayıtlarda sürüm çakışmasını; kritik bakiyelerde kısa süreli kilit ve sabit kilit sırasını uygula.
- [ ] `audit_events` ile başarılı işlem, ret ve hatayı ayır; secret veya gereksiz hassas payload loglama.
- [ ] Beklenmeyen hatada rollback, güvenli hata cevabı ve correlation ID davranışını doğrula.

## B04 — Ürün, depo ve stok (UI04, UI10, UI33–UI36)

- [ ] Ürün/depo tanımı, gerekli liste/detay sorguları ve pasifleştirmeyi oluştur.
- [ ] Stok giriş/çıkışı ve iki taraflı depo transferini stok defterine kaydet.
- [ ] Hareket defteri ile bakiye/maliyet görünümünü aynı işlemde güncelle.
- [ ] Ağırlıklı ortalama değerleme, yeniden sipariş eşiği ve yetkili kullanılabilirlik sorgularını uygula.
- [ ] Negatif stok, mükerrer hareket ve eksik transferi iş kurallarına göre reddet.
- [ ] Stok yetersizliği, eşzamanlı çıkış, transferde miktar/değer korunumu ve defter-bakiye tutarlılığını doğrula.

## B05 — Ticaret ve finans (UI05–UI14, UI36–UI42)

- [ ] Müşteri/tedarikçi ve sipariş liste/detay sorgularını oluştur (UI05–UI07).
- [ ] Satın alma taslağı, onaya gönderme ve yetkili karar akışını uygula; stale sürüm kararını reddet (UI07–UI08).
- [ ] Teslimatı sipariş, stok ve maliyet hareketleriyle tek transaction’da tamamla; tekrarında ek etki üretme (UI06, UI36).
- [ ] Onaylı satın alma mal kabulünü stok ve ilgili finans etkisiyle tek transaction’da uygula (UI09, UI34).
- [ ] Hesap planı, dengeli muhasebe fişi, kaynak referansı ve ters kayıt servislerini oluştur (UI14, UI40–UI42).
- [ ] Demo fatura/satır hesaplarını ve bağlı muhasebe kaydını uygula; tekrar işlemde çift kayıt engelle (UI11–UI12, UI37).
- [ ] Ödeme/tahsilat ve faturalara dağıtımda tahsisi kalan ödeme/fatura bakiyesiyle sınırla (UI13).
- [ ] Yetkili finans raporları ve kaynakla ilişkili yevmiye liste/detay sorgularını sun (UI14).
- [ ] Fazla teslim/mal kabulü, fazla ödeme dağıtımı ve dengesiz fişi reddet; kesin kayıtları düzeltme/ters kayıtla değiştir.
- [ ] Sipariş, teslimat, mal kabul, fatura, ödeme ve fiş yarıda kaldığında atomik rollback; tekrar ve eşzamanlılık davranışlarını doğrula.

## B06 — Üretim (UI15–UI18, UI33, UI35)

- [ ] Tek seviyeli BOM ve bileşenleri kaydet; üretimde kullanılan reçete sürümünü koru.
- [ ] Üretim emri gereksinimi, mevcut stok, eksik ve plan maliyetini hesapla (UI16).
- [ ] Planlama aşamasında fiziksel stok tüketme; malzeme yetersizliğinde tamamlama ve finans/stok kaydı yaratma (UI33).
- [ ] Tamamlamada gerçek bileşen tüketimi, kabul/ret edilen çıktı, maliyet ve stok/finans etkilerini tek transaction’da kaydet (UI17, UI35).
- [ ] Kaynak tüketimi ve fire raporunu üretim emri kaynaklarına bağla (UI18).
- [ ] Eksik stok, tutarsız çıktı, tekrar tamamlama ve maliyet hesabı senaryolarını doğrula.

## B07 — İnsan kaynakları (UI19–UI21, UI39)

- [ ] Sentetik personel kayıtları ve rol bazlı DTO alan filtresi oluştur (UI19).
- [ ] Kişinin kendi izin talebi, bakiye/çakışma kontrolü ve HR karar akışını uygula (UI20, UI39).
- [ ] Talep anında izin hakkını azaltma; onaylı kullanımdan bakiye türet.
- [ ] Çalışma ve mesai kayıtları ile HR tarafından erişilebilir raporu oluştur (UI20).
- [ ] Yalnızca açıklanabilir demo bordro taslağı sağla; resmî bordro, vergi, sigorta veya ödeme entegrasyonu ekleme (UI21).
- [ ] Başkası adına talep, eşzamanlı izin, yetkisiz maaş erişimi ve eksik bordro girdilerini doğrula.

## B08 — Sürdürülebilirlik ve nakliye (SDD kapsamı; mockup ekranı yok)

- [ ] Tüketim, kaynak, dönem, birim ve `Measured`/`Estimated`/`Unknown` durumunu sakla.
- [ ] Uyumlu sayaç farkı ve mesafe × litre/100 km hesabını backend’de uygula.
- [ ] Enerjiyi üretim/depo/taşıma kaydına; ortak taşıma yolculuğunu sevkiyatlara kontrollü dağıt.
- [ ] Kaynak miktarını aşan dağıtımı, çift sayımı ve belgelenmeyen birim dönüşümünü engelle.
- [ ] Gerçek ölçüm tahminin yerini aldığında geçmiş bağı koru ve aktif toplama ikisini birden katma.
- [ ] Geçerli çıktı/sevkiyat miktarıyla birim başına göstergeleri hesapla; eksik/uyumsuz veride nedenli hesaplanamadı sonucu döndür.
- [ ] Yalnızca sentetik veride 196/98 = 2 kWh/adet ve 200 × 8/100 = 16 tahmini litre örneklerini, sıfır payda ve birim uyuşmazlığını doğrula; gerçek saha ölçümü iddiası kurma.

## B09 — S10 dashboard, audit ve kontrollü ERP araçları (UI02, UI24–UI28)

- [ ] Rol kapsamına göre dashboard özetleri ve kaynak kayda referansları döndür (UI02).
- [ ] Audit trail’i yetkili ve salt okunur sorgula; hassas secret/payload döndürme (UI28).
- [ ] Tipli, sabit `IErpTools` sözleşmeleri ve backend adaptörleri sun; yalnızca mevcut ERP servislerini çağır.
- [ ] Allowlist’li okuma işlemlerini (stok, malzeme ihtiyacı, izin verilen finans özeti, kişinin kendi izin bağlamı, enerji göstergesi) güncel actor ile çalıştır.
- [ ] Yalnızca `CreatePurchaseDraft` ve `RequestOwnLeave` yazma eylemlerini normal ERP servislerine delege et; normal satın alma onayı/HR kararı akışını atlama.
- [ ] AI’dan gelen kullanıcı, rol, sahiplik, miktar, içerik veya `confirmed=true` değerlerini güvenilir kabul etme; actor/izin/kayıt sahipliği/sürüm/idempotency kontrolünü backend’de yap.
- [ ] Kullanıcı onayı/model cevabı beklerken transaction açık tutma.
- [ ] Kaynak kimliği, sorgu zamanı ve gerekiyorsa hesap yöntemi gibi ortak sözleşme alanlarını belgeleyip Cem’le entegrasyon bağımlılıklarını kaydet.
- [ ] S09 sohbeti, RAG, belge/sürüm/kaynak yönetimi, öneri depolama/koordinasyonu, prompt/model bağlantısı ve AI tablolarını yazma.
- [ ] Modelin SQL, tablo/metot adı veya kod üretimini çalıştırma; reddedilen/yetkisiz araç çağrılarını güvenli biçimde ele al.

## B10 — Yerel entegrasyon ve backend doğrulaması

- [ ] Satış → teslimat → stok/finans ve satın alma → mal kabul → fatura/ödeme akışlarını doğrula.
- [ ] Üretim → stok/finans ve üretim/nakliye → enerji raporu bağlarını doğrula.
- [ ] İzole yerel PostgreSQL/Supabase ortamında transaction, FK, kilit ve eşzamanlılık davranışlarını kontrol et.
- [ ] Sonradan gelen tekrar istek, kayıt sürümü değişikliği ve yetki kaldırılmasını doğrula.
- [ ] Başlangıç/kapanış, DB hatası ve bağlantı kesilmesinde yanlış başarı verilmesini engelle.
- [ ] Yerel kurulum, migration/seed ve yedek/geri yükleme adımlarını backend açısından belgele; yedeğin Supabase Auth ve özel dosyaların tamamını kapsamadığını belirt.
- [ ] Yalnızca gerçekten çalıştırılan doğrulamaları raporla; çalıştırılamayanı ve bekleyen ekip entegrasyonunu açık bırak.

## Sahiplik envanteri (AGENTS.md)

Yusuf’un SDD’de sahip olduğu 41 tablo:

- **S02 Kimlik (5):** `app_users`, `roles`, `permissions`, `user_roles`, `role_permissions`.
- **S03 Ticari (8):** `business_partners`, `orders`, `order_lines`, `purchase_decisions`, `deliveries`, `delivery_lines`, `receipts`, `receipt_lines`.
- **S04 Stok (5):** `products`, `warehouses`, `stock_movements`, `stock_lines`, `stock_balances`.
- **S05 Finans (7):** `accounts`, `journal_entries`, `journal_lines`, `invoices`, `invoice_lines`, `payments`, `allocations`.
- **S06 Üretim (4):** `boms`, `bom_components`, `production_orders`, `production_consumption`.
- **S07 İK (5):** `employees`, `leave_requests`, `leave_decisions`, `time_entries`, `payroll_drafts`.
- **S08 Enerji (5):** `transport_legs`, `transport_shares`, `energy_factors`, `energy_observations`, `energy_allocations`.
- **S10 Ortak (2):** `command_requests`, `audit_events`.

Supabase yönetilen `auth.users` tablosunu yeniden oluşturma. Dokuz S09 tablosu, pgvector ve belge depolama AI veri modeli Yusuf’un kapsamı değildir.

## Yusuf’un servis envanteri (AGENTS.md)

30 SDD servis tanımı: `ResolveActor`, `ChangeRoles`, `ProvisionAccount`; `SavePartner`, `SaveOrder`, `SubmitPurchase`, `DecidePurchase`, `Deliver`, `Receive`; `SaveProductOrWarehouse`, `ApplyMovement`, `GetAvailability`; `PostInvoice`, `AllocatePayment`, `PostOrReverseJournal`, `GetFinancialReport`; `SaveRecipe`, `GetRequirementsAndPlan`, `CompleteBatch`, `GetResourceReport`; `SaveEmployee`, `RequestOwnLeave`, `DecideLeave`, `ReviewTime`, `CalculatePayrollDraft`; `RecordElectricity`, `RecordTransport`, `GetIndicators`; `GetDashboard`, `ReadAudit`.

`Authorize`, `GetValuation`, `PostSourceJournal`, `AllocateEnergy`, unit of work ve tipli araç adaptörleri iç backend sözleşmeleridir. `AI01–AI07` Yusuf’un servis envanterine dahil değildir.
