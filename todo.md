# Yusuf Backend To Do

Bu liste `graduation-desing-project/AGENTS.md` kapsamına göre yalnızca Yusuf’un backend/veritabanı ve izinli ortak sözleşme işlerini içerir. UI kimlikleri mockup ile ekran/backend eşlemesi içindir; React ekranı geliştirme görevi değildir. S09 AI uygulaması bu listeye dahil değildir.

## Durum özeti

- [x] **B00 — Başlangıç:** AGENTS.md’de kayıtlı backend iskeleti, ortak API ilkeleri ve yerel çalıştırma hazırlığı. Belirtilen doğrulama: derleme, 16/16 test, VS Code F5.
- [x] **B01–B08, B10:** Tamamlandı. Doğrulama `docs/PROGRESS.md` kaydına dayanır (19 Kasım 2026: 76/76 backend testi — birim 56, PostgreSQL 20; gerçek Auth ile dokuz sentetik hesap; yedek/geri yükleme).
- [x] **B09:** Dashboard, audit, `IErpTools` okuma adaptörleri ve `ai_proposals` üzerinden sahip onaylı `CreatePurchaseDraft`/`RequestOwnLeave` yazmaları tamamlandı (27 Kasım 2026). 28 Kasım 2026: S09 asistanı Gemini ile bağlı ve bu iki öneriyi kendi araçlarıyla hazırlar (B14).
- Yeniden doğrulama (27 Kasım 2026): `~/.dotnet` altındaki .NET 10.0.300 ile 56/56 birim + 22/22 PostgreSQL testi geçti (AI öneri testleri dahil); API `/health/ready` = ready; dokuz sentetik hesap gerçek Supabase girişiyle `/api/v1/me` ve rol listelerini hatasız okudu.

## B01 — Veritabanı altyapısı ve temel tanımlar

- [x] Özel ERP şeması ve EF Core/Npgsql model/migration düzenini oluştur.
- [x] UUID, FK, UNIQUE, gerekli satır kısıtları ve sürüm alanlarını uygula.
- [x] Bağımlılık sırasına göre kullanıcı/rol, ürün/depo ve hesap temel tablolarını oluştur.
- [x] Migration hesabı ile sınırlı runtime DB hesabını ayır.
- [x] ERP şemasını Supabase Data API’den kapalı tut; tarayıcı rollerine doğrudan ERP tablo yazımı açma.
- [x] Yalnızca sentetik veriyle, açıkça çalıştırılan ve tekrar güvenli seed düzeni kur; her uygulama açılışında demo hesap/veri üretme.
- [x] İzole geliştirme ortamına sıfırdan kurulum ve constraint doğrulaması yap; gerçek veriye bağlı yıkıcı migration çalıştırma.

## B02 — Kimlik ve yetkilendirme (UI01, UI03, UI19, UI39)

- [x] Supabase JWT imza, issuer, audience ve süre doğrulamasını uygula; güvenilen anahtar ayarlarını doğrula.
- [x] Güncel `app_users`, roller ve izinlerden actor bağlamını çözümle; istemci metadata’sını yetki kaynağı kabul etme.
- [x] Pasif/eşleştirilmemiş kullanıcıyı ve yetkisiz eylemi reddet.
- [x] Kullanıcı/rol yönetimi ve Auth kimliği eşleştirme backend servislerini oluştur.
- [x] Kullanıcı silme yerine pasifleştirme ve geçmiş FK ilişkilerini koruma davranışını uygula.
- [x] Kişisel İK işlemlerinde employee ID’yi doğrulanmış actor’dan çıkar; istemciden başka çalışan kimliğini kabul etme.
- [x] Yetkisiz API çağrısı, kaldırılmış rol, pasif kullanıcı, başka çalışanın kaydı ve yetki değişimi senaryolarını doğrula.

## B03 — Ortak komut, transaction, idempotency ve audit

- [x] Çağıranın sahip olduğu unit of work/transaction sınırını kur; alt servislerde bağımsız commit kullanma.
- [x] `command_requests` üzerinden actor + action + requestId + payload hash ve özgün sonuç çözümlemesini uygula.
- [x] Aynı requestId ile aynı içerikte önceki sonucu döndür; farklı içerikte çakışma üret.
- [x] Düzenlenebilir kayıtlarda sürüm çakışmasını; kritik bakiyelerde kısa süreli kilit ve sabit kilit sırasını uygula.
- [x] `audit_events` ile başarılı işlem, ret ve hatayı ayır; secret veya gereksiz hassas payload loglama.
- [x] Beklenmeyen hatada rollback, güvenli hata cevabı ve correlation ID davranışını doğrula.

## B04 — Ürün, depo ve stok (UI04, UI10, UI33–UI36)

- [x] Ürün/depo tanımı, gerekli liste/detay sorguları ve pasifleştirmeyi oluştur.
- [x] Stok giriş/çıkışı ve iki taraflı depo transferini stok defterine kaydet.
- [x] Hareket defteri ile bakiye/maliyet görünümünü aynı işlemde güncelle.
- [x] Ağırlıklı ortalama değerleme, yeniden sipariş eşiği ve yetkili kullanılabilirlik sorgularını uygula.
- [x] Negatif stok, mükerrer hareket ve eksik transferi iş kurallarına göre reddet.
- [x] Stok yetersizliği, eşzamanlı çıkış, transferde miktar/değer korunumu ve defter-bakiye tutarlılığını doğrula.

## B05 — Ticaret ve finans (UI05–UI14, UI36–UI42)

- [x] Müşteri/tedarikçi ve sipariş liste/detay sorgularını oluştur (UI05–UI07).
- [x] Satın alma taslağı, onaya gönderme ve yetkili karar akışını uygula; stale sürüm kararını reddet (UI07–UI08).
- [x] Teslimatı sipariş, stok ve maliyet hareketleriyle tek transaction’da tamamla; tekrarında ek etki üretme (UI06, UI36).
- [x] Onaylı satın alma mal kabulünü stok ve ilgili finans etkisiyle tek transaction’da uygula (UI09, UI34).
- [x] Hesap planı, dengeli muhasebe fişi, kaynak referansı ve ters kayıt servislerini oluştur (UI14, UI40–UI42).
- [x] Demo fatura/satır hesaplarını ve bağlı muhasebe kaydını uygula; tekrar işlemde çift kayıt engelle (UI11–UI12, UI37).
- [x] Ödeme/tahsilat ve faturalara dağıtımda tahsisi kalan ödeme/fatura bakiyesiyle sınırla (UI13).
- [x] Yetkili finans raporları ve kaynakla ilişkili yevmiye liste/detay sorgularını sun (UI14).
- [x] Fazla teslim/mal kabulü, fazla ödeme dağıtımı ve dengesiz fişi reddet; kesin kayıtları düzeltme/ters kayıtla değiştir.
- [x] Sipariş, teslimat, mal kabul, fatura, ödeme ve fiş yarıda kaldığında atomik rollback; tekrar ve eşzamanlılık davranışlarını doğrula.

## B06 — Üretim (UI15–UI18, UI33, UI35)

- [x] Tek seviyeli BOM ve bileşenleri kaydet; üretimde kullanılan reçete sürümünü koru.
- [x] Üretim emri gereksinimi, mevcut stok, eksik ve plan maliyetini hesapla (UI16).
- [x] Planlama aşamasında fiziksel stok tüketme; malzeme yetersizliğinde tamamlama ve finans/stok kaydı yaratma (UI33).
- [x] Tamamlamada gerçek bileşen tüketimi, kabul/ret edilen çıktı, maliyet ve stok/finans etkilerini tek transaction’da kaydet (UI17, UI35).
- [x] Kaynak tüketimi ve fire raporunu üretim emri kaynaklarına bağla (UI18).
- [x] Eksik stok, tutarsız çıktı, tekrar tamamlama ve maliyet hesabı senaryolarını doğrula.

## B07 — İnsan kaynakları (UI19–UI21, UI39)

- [x] Sentetik personel kayıtları ve rol bazlı DTO alan filtresi oluştur (UI19).
- [x] Kişinin kendi izin talebi, bakiye/çakışma kontrolü ve HR karar akışını uygula (UI20, UI39).
- [x] Talep anında izin hakkını azaltma; onaylı kullanımdan bakiye türet.
- [x] Çalışma ve mesai kayıtları ile HR tarafından erişilebilir raporu oluştur (UI20).
- [x] Yalnızca açıklanabilir demo bordro taslağı sağla; resmî bordro, vergi, sigorta veya ödeme entegrasyonu ekleme (UI21).
- [x] Başkası adına talep, eşzamanlı izin, yetkisiz maaş erişimi ve eksik bordro girdilerini doğrula.

## B08 — Sürdürülebilirlik ve nakliye (SDD kapsamı; mockup ekranı yok)

- [x] Tüketim, kaynak, dönem, birim ve `Measured`/`Estimated`/`Unknown` durumunu sakla.
- [x] Uyumlu sayaç farkı ve mesafe × litre/100 km hesabını backend’de uygula.
- [x] Enerjiyi üretim/depo/taşıma kaydına; ortak taşıma yolculuğunu sevkiyatlara kontrollü dağıt.
- [x] Kaynak miktarını aşan dağıtımı, çift sayımı ve belgelenmeyen birim dönüşümünü engelle.
- [x] Gerçek ölçüm tahminin yerini aldığında geçmiş bağı koru ve aktif toplama ikisini birden katma.
- [x] Geçerli çıktı/sevkiyat miktarıyla birim başına göstergeleri hesapla; eksik/uyumsuz veride nedenli hesaplanamadı sonucu döndür.
- [x] Yalnızca sentetik veride 196/98 = 2 kWh/adet ve 200 × 8/100 = 16 tahmini litre örneklerini, sıfır payda ve birim uyuşmazlığını doğrula; gerçek saha ölçümü iddiası kurma.

## B09 — S10 dashboard, audit ve kontrollü ERP araçları (UI02, UI24–UI28)

> AI yazmaları önerilir, yalnızca öneri sahibinin ayrı onayıyla tek transaction'da normal servise delege edilir ([AI-INTEGRATION.md](docs/AI-INTEGRATION.md)). 22/22 PostgreSQL testi, sahip dışı/eski sürüm/süresi dolmuş/değiştirilmiş/reddedilmiş/rol kaldırılmış onayları kapsar.


- [x] Rol kapsamına göre dashboard özetleri ve kaynak kayda referansları döndür (UI02).
- [x] Audit trail’i yetkili ve salt okunur sorgula; hassas secret/payload döndürme (UI28).
- [x] Tipli, sabit `IErpTools` sözleşmeleri ve backend adaptörleri sun; yalnızca mevcut ERP servislerini çağır.
- [x] Allowlist’li okuma işlemlerini (stok, malzeme ihtiyacı, izin verilen finans özeti, kişinin kendi izin bağlamı, enerji göstergesi) güncel actor ile çalıştır.
- [x] Yalnızca `CreatePurchaseDraft` ve `RequestOwnLeave` yazma eylemlerini normal ERP servislerine delege et; normal satın alma onayı/HR kararı akışını atlama.
- [x] AI’dan gelen kullanıcı, rol, sahiplik, miktar, içerik veya `confirmed=true` değerlerini güvenilir kabul etme; actor/izin/kayıt sahipliği/sürüm/idempotency kontrolünü backend’de yap.
- [x] Kullanıcı onayı/model cevabı beklerken transaction açık tutma.
- [x] Kaynak kimliği, sorgu zamanı ve gerekiyorsa hesap yöntemi gibi ortak sözleşme alanlarını belgeleyip Cem’le entegrasyon bağımlılıklarını kaydet.
- [x] S09 sohbeti, RAG, belge/sürüm/kaynak yönetimi, öneri depolama/koordinasyonu, prompt/model bağlantısı ve AI tablolarını yazma.
- [x] Modelin SQL, tablo/metot adı veya kod üretimini çalıştırma; reddedilen/yetkisiz araç çağrılarını güvenli biçimde ele al.

## B10 — Yerel entegrasyon ve backend doğrulaması

- [x] Satış → teslimat → stok/finans ve satın alma → mal kabul → fatura/ödeme akışlarını doğrula.
- [x] Üretim → stok/finans ve üretim/nakliye → enerji raporu bağlarını doğrula.
- [x] İzole yerel PostgreSQL/Supabase ortamında transaction, FK, kilit ve eşzamanlılık davranışlarını kontrol et.
- [x] Sonradan gelen tekrar istek, kayıt sürümü değişikliği ve yetki kaldırılmasını doğrula.
- [x] Başlangıç/kapanış, DB hatası ve bağlantı kesilmesinde yanlış başarı verilmesini engelle.
- [x] Yerel kurulum, migration/seed ve yedek/geri yükleme adımlarını backend açısından belgele; yedeğin Supabase Auth ve özel dosyaların tamamını kapsamadığını belirt.
- [x] Yalnızca gerçekten çalıştırılan doğrulamaları raporla; çalıştırılamayanı ve bekleyen ekip entegrasyonunu açık bırak.

## Faz 1 — Kullanılabilir çekirdek (geliştirme raporu)

Kaynak: [Atlas ERP — Geliştirme ve AI Yol Haritası Raporu](https://claude.ai/artifact/PXWUNYiEkqrhEvyErTZsqw). Çıkış ölçütü: canlı modda boş/sabit alan yok, sohbet açık.

### B11 — Canlı modda eksik veri alanları

> 27 Kasım 2026: `MasterDataFields` migration'ı (ek kolonlar, yıkıcı değil), `BANK` hesabı seed'i; 56/56 birim + 23/23 PostgreSQL testi; canlı API'de doğrulandı.
- [x] İş ortağına vergi no, şehir ve ödeme vadesi kolonları; fatura vadesi iş ortağı vadesinden.
- [x] Depoya şehir kolonu.
- [x] Siparişe depo ve not kolonları; `localStorage` kullanımını kaldır.
- [x] Personele departman, unvan, işe giriş tarihi kolonları.
- [x] Kullanıcı listesinde e-posta (Supabase Auth'tan).
- [x] Ödeme komutunda Banka/Kasa hesap seçimi.
- [x] Bordro taslağı ekranında backend bordro ucunu kullan.

### B12 — Satış ve fiyat temelleri

> 27 Kasım 2026: `QuotesReturnsPrices` migration'ı (ek kolon + iki değişmez iade tablosu, koruma trigger'ı); 80/80 backend testi (PostgreSQL 24); canlı API'de teklif → sipariş → teslimat → iade denendi; tutarlılık kontrolü geçti.

- [x] Ürün satış fiyatı; satış formunda varsayılan fiyat. Satır iskontosu formda uygulanır, siparişe net birim fiyat yazılır.
- [x] Satış teklifi (`Quote`, stok ayırmaz) ve teklifi siparişe çevirme.
- [x] Satış ve satın alma iadesi: teslim/kabul edilmiş, henüz faturalanmamış miktar; stok ve muhasebe ters hareketi aynı transaction'da. Satış iadesi çıkış maliyetinden, alım iadesi irsaliye maliyetinden döner.
- [ ] Faturalanmış mal iadesi için alacak dekontu (credit note) ve fatura bakiyesi düzeltmesi.

### B13 — Dışa aktarma

> 27 Kasım 2026: uygulandı; TypeScript ve build geçti. Tarayıcıda elle denenmedi, bu yüzden kutular açık.

- [ ] Liste ekranlarından Excel dışa aktarma: her tabloda "Export CSV" (filtrelenmiş/sıralı tüm satırlar, UTF-8 BOM ile Excel'de doğrudan açılır).
- [ ] Fatura ve sipariş için PDF çıktısı: ayrıntı sayfasında "Print / PDF" (tarayıcı yazdırma; menü, başlık ve düğmeler yazdırmada gizli).

### B14 — Model sağlayıcısı ve sohbet

> 28 Kasım 2026: Gemini bağlı (yoğunlukta tek tur için yedek model, araç çalıştıktan sonra yedeğe geçilmez). Araçların hepsi gerçek Gemini ile canlı API'de, asistan sayfası Playwright ile dokuz rolün ilgili senaryolarında tarayıcıda denendi. 110/110 backend testi.
- [x] Backend'de model sağlayıcısı bağlantısı; API anahtarı yalnızca sunucuda (`appsettings.Local.json` / `GEMINI_API_KEY`).
- [x] Sohbetin beş okuma aracını ve iki öneri aracını sabit tipli araç çağrısıyla kullanması (ek olarak tahmin, anomali ve denetim araçları; yalnızca o turda sunulan araç çalışır).
- [x] Asistan sayfasında sohbet, kaynak bağlantıları ve öneri onayı.

## Faz 2 — AI özellikleri

Çıkış ölçütü: PDF'ten onaylı taslak demosu.

### B15 — Belge ve AI yazma yardımcıları

> 28 Kasım 2026: `AiDocumentsRecruitment` migration'ı (ek tablo + kolon, yıkıcı değil; önce `.local/backups/` yedeği). Sentetik PDF faturadan öneri → onay → siparişte kaynak belge gerçek Gemini ve tarayıcıda denendi.
- [x] Belge eki (fatura PDF, irsaliye): kullanıcı kararıyla Supabase Storage yerine PostgreSQL'de, değişmez `document_attachments` tablosunda (PDF/DOCX/TXT, en fazla 2 MB, sahibine göre okuma yetkisi).
- [x] Belgeden satın alma taslağı önerisi; öneri panelinde ve onaylanınca siparişin "Documents" kartında kaynak belge. **Fatura önerisi yapılmadı:** AGENTS.md üçüncü bir AI yazma eylemine izin vermiyor; karar gerekir.
- [x] Doğal dille işlem: metinden satın alma veya izin önerisi (asistanın `propose_purchase_draft` / `propose_own_leave` araçları).

### B16 — Tahmin

> 28 Kasım 2026: deterministik hesaplar `/api/v1/insights/*`; AI yalnızca açıklar. Canlı demo verisi `scripts/demo-activity.py` ile.
- [x] Stok tükenme tahmini (son 30 gün çıkışı, gün cinsinden stok, tükenme tarihi, önerilen miktar; AI açıklaması; satırdan sahip onaylı satın alma önerisi).
- [x] 30/60/90 gün nakit akışı tahmini (yalnızca `finance.detail` / `finance.summary`).

## Faz 3 — Genişleme (zaman kalırsa)

Çıkış ölçütü: sunum öncesi tam test.

### B17 — AI içgörü

> 28 Kasım 2026: anlatıcı yalnızca kullanıcının görebildiği verileri `[F1]` etiketleriyle alır, araç çağırmaz, kayıt değiştirmez. Eşikler `Insights` ayar bölümünde (demo varsayılanları; AI başarı ölçütü değil).
- [x] Anomali uyarısı: olağandışı fiyat (medyandan ≥%30), tekrar eden fatura (aynı iş ortağı/tür/tutar, 14 gün), beklenmeyen fire (ret veya malzeme aşımı ≥%5).
- [x] Satın alma onay özeti ve pano anlatıcısı.
- [x] Sürdürülebilirlik açıklayıcısı (kaynak kayıtlı, bilinmeyen veri sıfır sayılmaz; şirket geneli `energy.read` ister).
- [x] Prosedür asistanı (RAG) ve denetim soru-cevap (asistanın `get_audit_events` aracı, yalnızca `audit.read`).

### B18 — İşlev genişletme
- [ ] Cari hesap ekstresi ve müşteri kredi limiti.
- [ ] Stok sayımı ve lot/seri takibi.
- [ ] Satın alma talebi.
- [ ] Çok para birimi ve kur.
- [ ] Bütçe ve fiili karşılaştırma.
- [ ] Çok seviyeli reçete ve MRP.
- [ ] Dönem kapanışı ve banka mutabakatı.

### B19 — Kalite ve altyapı
- [ ] Frontend uçtan uca testleri (Playwright): giriş, sipariş, onay akışı.
- [ ] Sayfa bazında kod bölme (paket 542 kB).
- [ ] Liste uçlarında sunucu sayfalaması.
- [ ] Kurulum belgesi (`README.md`) ve VS Code görevlerinde .NET yolu.
- [ ] Onay bekleyen işler için uygulama içi bildirim.

## B20 — İK işe alım: ATS / CV değerlendirme

İlke: puanı açıklanabilir anahtar kelime kuralları verir; sistem kimseyi kendisi reddetmez, "elenmeye aday" işaretler, kararı İK verir. CV kişisel veridir: yalnızca `hr.recruit` yetkisi, audit, sentetik demo verisi.

### B20a — İlan, anahtar kelime, CV yükleme

> 27 Kasım 2026: `Recruitment` migration'ı (3 yeni tablo; `application_files` değişmez), PdfPig + DocumentFormat.OpenXml; 81/81 backend testi (PostgreSQL 25); canlı API'de ilan + CV yükleme + yetki reddi denendi. Frontend sayfası derleniyor, tarayıcıda denenmedi. CV dosyaları Storage yerine veritabanında (`bytea`) tutuluyor; yerel Supabase'de Storage servisi çalışmıyor.
> Düzeltme: genel 128 KB istek sınırı CV yüklemesini 413 ile kesiyordu (test sunucusu Kestrel sınırını uygulamadığı için testler yakalamadı). Yalnızca yükleme ucu 3 MB; canlı Kestrel'de 1,5 MB yükleme geçti, diğer uçlar 413 vermeye devam ediyor.
- [x] `job_postings` (başlık, açıklama, durum, en düşük puan, anahtar kelimeler: ağırlık 1–5, zorunlu, eş anlamlılar) ve `applications` + `application_files` tabloları.
- [x] `hr.recruit` yetkisi (HR Officer); ilan oluşturma/düzenleme ve listeleme API'si.
- [x] CV yükleme (PDF/DOCX/TXT, en fazla 2 MB), metin çıkarma, okunamayan dosyayı işaretleme, aynı ilana aynı dosyanın tekrarını reddetme.
- [ ] Frontend (yazıldı, tarayıcıda doğrulanacak; demo modunda yalnızca bilgi mesajı): İşe alım sayfası, ilan editörü, çoklu CV yükleme, başvuru listesi ve CV metni görüntüleme.

### B20b — Kural tabanlı puanlama

> 27 Kasım 2026: `Screening` migration'ı (`screening_results` değişmez geçmiş, başvuruya skor/bant/öneri/karar notu kolonları); 93/93 backend testi (birim 67, PostgreSQL 26); canlı API'de yeniden puanlama denendi. Frontend derleniyor, tarayıcıda denenmedi.
- [x] Türkçe karakter katlama, eş anlamlılar, kelime sınırı eşleşmesi; ağırlıklı uyum puanı (0–100) ve bant (Güçlü/Orta/Zayıf).
- [x] Sıfır eşleşme veya eksik zorunlu kelime: "elenmeye aday" + gerekçe; eşik altı: "zayıf".
- [x] Değişmez `screening_results` (eşleşen/eksik kelimeler, kural sürümü); ilan değişince yeniden puanlama.
- [ ] (Backend tamam; ekran tarayıcıda doğrulanacak) Sıralı aday listesi, en iyi aday, aday detayında vurgulanmış kelimeler; sürüm kontrollü toplu karar (kısa liste / ret / mülakat).
- [x] Birim ve PostgreSQL testleri (katlama, eş anlamlı, "Java" ≠ "JavaScript", sıfır eşleşme, yetkisiz erişim, eski sürümle karar).

### B20c — AI katmanı (B14 sonrası)

> 28 Kasım 2026: CV metni barındırılan modele yalnızca `Knowledge:Recruitment:AllowHostedModel=true` ile gider (varsayılan kapalı; yerel demoda sentetik CV'ler için açık) veya Ollama kullanılır. Gerçek Gemini ve tarayıcıda denendi; PostgreSQL testleri koruma tetikleyicisinin daraltıldığını da doğrular.
- [x] Anlamsal eşleşme ayrı "AI similarity" sütunu olarak (değişmez `application_ai_scores` geçmişi); kural puanını değiştirmez.
- [x] İlan metninden anahtar kelime önerisi; korunan özellikler elenir. **`ai_proposals` kullanılmadı** (AGENTS.md üçüncü AI yazma eylemine izin vermiyor): öneriler kaydedilmez, İK seçtiklerini normal ilan güncellemesiyle ekler.
- [x] Aday–ilan karşılaştırma özeti (numaralı CV cümlelerine `[S1]` kaynakla; puan veya işe alım tavsiyesi vermez).
- [x] Saklama süresi sonunda CV metni, dosyası ve iletişim bilgisinin anonimleştirilmesi: `--anonymize-cvs` bakım görevi (`Recruitment:RetentionDays`, varsayılan 180), yalnızca migration hesabıyla; `application_files` tetikleyicisi yalnızca anonimleştirilmiş başvurunun dosya baytlarının silinmesine izin verir.

## B21 — Entegrasyonlar: e-posta, takvim, Google, webhook, kur

> 27 Kasım 2026: `Integrations` migration'ı (`outbox_messages`, mülakat kolonları); 99/99 backend testi (birim 70, PostgreSQL 29); gerçek SMTP ile Mailpit'e satın alma ve mülakat maili, canlı TCMB kurları doğrulandı. Ayrıntı: [docs/INTEGRATIONS.md](docs/INTEGRATIONS.md).

- [x] Transactional outbox + arka plan gönderici (yeniden deneme, gerekçeli `Skipped`), yönetimde mesaj kayıtları.
- [x] SMTP e-posta (yerelde Mailpit): satın alma gönderimi/kararı, izin talebi/kararı (+ `.ics`), haftalık yönetim özeti.
- [x] Maildeki bağlantıyla kayda gitme (giriş sonrası istenen sayfaya dönüş).
- [x] Takvime ekle: izinlerde ve mülakatta Google Calendar bağlantısı ve `.ics` dosyası.
- [x] Mülakat planlama ve aday davet maili (`.ics` ekli).
- [x] Slack/Teams webhook (aday verisi gönderilmez) — yerel dinleyiciyle test edildi.
- [x] TCMB döviz kurları ve panelde kur kartı.
- [ ] Google Meet ile mülakat — kod hazır; Google OAuth kimlik bilgisi gelince (`scripts/google-oauth.py`) canlı doğrulanacak.
- [ ] Google Sheets'e gönderme — kod hazır; aynı kimlik bilgisiyle doğrulanacak.
- [ ] Google ile giriş — `supabase/config.toml`'da kapalı hazır; Google web istemcisi ve Supabase yeniden başlatma gerekiyor.

## B22 — Sonraki entegrasyon fikirleri

- [ ] Banka ekstresi içe aktarma (CSV/MT940) ve açık faturalarla otomatik eşleştirme.
- [ ] Sunucuda PDF fatura/irsaliye ve maile ekleme.
- [ ] Barkod/QR ile depoda ürün okutma.
- [ ] Dış sistemler için webhook abonelikleri ve API anahtarları.
- [ ] e-Fatura için UBL-TR XML üretimi (GİB entegrasyonu entegratör gerektirir).
- [ ] Kalıcı bildirim merkezi (okundu/okunmadı).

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
