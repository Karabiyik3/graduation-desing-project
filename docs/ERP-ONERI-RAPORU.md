# ERP sistemi: eksikler ve 50 geliştirme önerisi

Tarih: 9 Aralık 2026 · Kapsam: `arda/frontend` dalındaki kod (frontend + backend modülleri)

## Sistemin bugünkü durumu

Sistem bir .NET modular monolith (Commerce, Finance, HumanResources, IdentityAccess, Inventory, Platform, Production, Sustainability) ile React/Vite istemcisinden oluşuyor. İstemci iki modda çalışıyor: tarayıcı belleğinde tutulan demo verisi ve `VITE_DATA_MODE=live` ile ERP API'si.

Çalışan akışlar:

- Satış teklifi → siparişe çevirme → teslimat → fatura → tahsilat eşleştirme
- Satın alma taslağı → onay/ret → mal kabul → fatura
- Stok hareketleri, depolar arası transfer, ağırlıklı ortalama maliyetle stok değeri
- Sürümlü reçete, üretim emri, malzeme ihtiyacı, fire ile tamamlama
- İzin talebi ve onayı, puantaj, örnek bordro taslağı
- İlan bazlı anahtar kelimeli CV puanlama, mülakat planlama (ICS veya Google Meet)
- Enerji ve taşıma kayıtları; bilinmeyen veri sıfır sayılmıyor
- AI önerileri (satın alma taslağı, kendi izin talebi), 15 dakika geçerli, kullanıcı onayı şart
- Denetim kaydı, rol tabanlı izinler, kayıtlar silinmiyor, ters kayıtla düzeltiliyor

Güçlü taraflar: her işlem stok, muhasebe ve denetimi tek transaction içinde yazıyor; sürüm kontrolü (eşzamanlı düzenleme hatası) var; backend'de PostgreSQL üzerinde entegrasyon testleri, sayfalama testleri ve rate limiting bulunuyor.

Zayıf taraflar özetle: muhasebe tarafı tek para birimli ve dönem kavramı yok; stokta lot/seri ve sayım yok; frontend'in otomatik testi yok; ana paket 542 kB ve sayfalara bölünmemiş; arayüz yalnızca İngilizce.

Aşağıdaki öneriler modüle göre gruplandı. **[todo]** işareti, maddenin `todo.md`'de zaten açık olduğunu gösterir. Öncelik: **Y** yüksek, **O** orta, **D** düşük.

## Satış ve satın alma

1. **Cari hesap ekstresi (Y) [todo].** Müşteri ve tedarikçi için tarih aralıklı borç/alacak hareketi ve bakiye ekranı yok. Fatura ve tahsilat verisi zaten var; eksik olan, bunları cari bazında sıralayan bir okuma ucu ve ekran.
2. **Müşteri kredi limiti (Y) [todo].** Sipariş onayında açık bakiye + yeni sipariş tutarı limiti aşıyorsa uyarı veya onaya düşürme.
3. **Satın alma talebi (O) [todo].** Bugün satın alma doğrudan taslak siparişle başlıyor. Depo veya üretim çalışanının talep açıp satın almacının bunu siparişe dönüştürmesi, yetki ayrımını netleştirir.
4. **Tedarikçi fiyat listesi (O).** Ürün–tedarikçi bazında son alış fiyatı ve teslim süresi. Satın alma taslağında fiyat alanı buradan dolabilir; AI önerisi de bu veriyi kullanabilir.
5. **Satış fiyat listesi ve iskonto (O).** Ürün kartında tek satış fiyatı var. Müşteri grubuna göre fiyat ve satır iskontosu yok.
6. **Kısmi teslimat takibi (O).** Siparişte kalan miktar hesaplanıyor; ekranda satır bazında "sipariş / teslim / faturalanan / kalan" sütunları birlikte gösterilirse depo ve finans aynı tabloya bakar.
7. **Teklif geçerlilik tarihi (D).** Süresi geçen teklifler otomatik "Expired" durumuna geçmeli; siparişe çevirme engellenmeli.
8. **Sipariş iptali (O).** Teslimatı başlamamış siparişi gerekçeyle iptal etme akışı ekranda görünmüyor. Rezervasyonun (kullanılabilir stok) geri bırakılması gerekir.
9. **Alacak dekontu (Y) [todo].** Faturalanmış malın iadesi şu an engelleniyor ("Invoiced goods need a credit note"). Dekont olmadan iade döngüsü kapanmıyor.

## Stok ve depo

10. **Stok sayımı (Y) [todo].** Sayım fişi, sayılan ve sistem miktarı farkı, farkın onayla düzeltme hareketine dönüşmesi.
11. **Lot ve seri numarası (O) [todo].** Gıda, kimya veya elektronik senaryosunda geri çağırma için gerekli. Mal kabulde lot girişi, teslimatta lot seçimi.
12. **Depo içi lokasyon (raf/göz) (D).** Depo tek seviye. Büyük depolarda toplama listesi için lokasyon gerekir.
13. **Otomatik yeniden sipariş önerisi (O).** Pano "reorder level" altındaki ürünleri listeliyor ama aksiyon yok. Listeden tek tıkla satın alma taslağı oluşturma eklenebilir; onay akışı aynı kalır.
14. **Stok yaşlandırma raporu (D).** Son hareketten bu yana geçen gün sayısına göre ölü stok listesi.
15. **Barkod / QR ile hareket girişi (D).** Mal kabul ve teslimatta ürün kodunu kamerayla okutma. Tarayıcı kamera API'si yeterli, yeni servis gerekmiyor.
16. **Birim dönüşümü (O).** Koli ile alıp adetle satma durumu modellenmemiş. Ürün kartına alış birimi ve çarpan.

## Finans ve muhasebe

17. **Çok para birimi (Y) [todo].** Panoda kur tablosu var ama fatura ve ödeme yalnızca TRY. Döviz faturada kur, kur farkı kaydı.
18. **Dönem kapanışı (Y) [todo].** Kapanmış aya kayıt atılmasını engelleyen dönem kilidi. Denetim açısından en eksik parça bu.
19. **Banka mutabakatı (O) [todo].** Banka ekstresi (CSV) yükleyip tahsilat/ödemelerle eşleştirme.
20. **Yaşlandırılmış alacak/borç raporu (Y).** 0–30, 31–60, 61–90, 90+ gün kırılımı. Faturada `dueDate` alanı olduğu için hesap mevcut veriyle yapılabilir.
21. **Vade ve gecikme uyarısı (O).** Vadesi geçen faturalar panoda ve bildirimde görünmeli.
22. **KDV oranları ve KDV raporu (Y).** Fatura satırında KDV alanı var; dönemlik hesaplanan/indirilecek KDV özeti ve oran bazında kırılım yok. Türkiye senaryosunda beyanname için gerekli.
23. **Bilanço ve gelir tablosu (O).** `/finance/reports` özet veriyor; hesap planına göre gruplanmış iki standart rapor eksik.
24. **Bütçe–fiili karşılaştırma (D) [todo].** Hesap veya maliyet merkezi bazında aylık bütçe girişi.
25. **Nakit akışı tahmini (O) [todo].** Açık fatura vadelerinden 30/60/90 günlük deterministik tahmin; AI açıklaması isteğe bağlı.
26. **Masraf merkezi / departman boyutu (D).** Yevmiye satırına departman etiketi; üretim ve İK maliyetlerini ayırmayı sağlar.

## Üretim

27. **Çok seviyeli reçete ve MRP (O) [todo].** Yarı mamulün kendi reçetesi olduğunda ihtiyaç hesabı tek seviyede kalıyor.
28. **Üretim maliyet raporu (Y).** Emir bazında planlanan ve fiili malzeme maliyeti, fire maliyeti. Planlanan malzeme maliyeti API'de zaten var.
29. **İş istasyonu ve kapasite (D).** Emirlerin makine/hat bazında takvime yerleştirilmesi; şu an yalnızca tarih var.
30. **Kalite kontrol adımı (O).** Tamamlanan üretim veya mal kabul için "kontrol bekliyor / kabul / ret" durumu ve ret miktarının karantina deposuna alınması.
31. **Fire nedeni (D).** Fire miktarı giriliyor ama nedeni yok. Kod listesiyle girilirse anomali analizi anlam kazanır.

## İnsan kaynakları ve işe alım

32. **İzin takvimi görünümü (O).** Ekip bazında kim hangi gün izinli, aylık takvimde. Yönetici onay verirken çakışmayı görür.
33. **Resmi tatil takvimi (Y).** İş günü hesabı hafta sonunu dışlıyor; resmi tatiller tanımlı değilse izin günü yanlış düşer.
34. **Bordro kesintilerinin gerçek kurala bağlanması (D).** Ekranda "Demo deduction" yazıyor. Proje kapsamı gereği demo kalabilir; kalacaksa rapor ve sunumda bu açıkça belirtilmeli.
35. **Çalışan özlük belgeleri (D).** Sözleşme, sertifika gibi dosyalar; Supabase Storage maddesiyle birlikte ele alınabilir.
36. **Aday adayı karşılaştırma (O).** İki-üç adayı yan yana puan, eşleşen anahtar kelime ve mülakat notuyla gösteren ekran.
37. **Mülakat değerlendirme formu (O).** Mülakattan sonra puan ve not girilmiyor; işe alım kararı yalnızca CV puanına dayanıyor gibi görünüyor.
38. **KVKK saklama süresi (Y).** Reddedilen adayların CV'leri için saklama süresi ve süre sonunda anonimleştirme. Gerçek kişisel veri olmasa da tasarımda yer almalı.

## Sürdürülebilirlik

39. **Karbon emisyonu (O).** Enerji ve yakıt kayıtlarına belgelenmiş emisyon katsayısı eklenirse kg CO₂e hesaplanabilir. Mevcut "dönüşüm katsayısı olmadan toplama yok" kuralı aynen korunur.
40. **Ürün başına enerji trendi (D).** Aylık grafik; tek dönem değeri yerine gidişat.
41. **Eksik veri hatırlatması (D).** Ay sonunda ölçüm girilmemiş sayaçların listesi.

## Platform, güvenlik ve yönetim

42. **Uygulama içi bildirim merkezi (Y) [todo].** Onay bekleyen sipariş, izin ve AI önerisi için okunmamış sayısı ve liste.
43. **İki aşamalı doğrulama (O).** Supabase Auth TOTP destekliyor; en azından admin ve finance rolleri için açılabilir.
44. **Rol izin matrisi ekranı (O).** `permissions.ts` içindeki matris yalnızca kodda. Admin'in hangi rolün neyi yapabildiğini salt okunur görmesi denetimi kolaylaştırır.
45. **Denetim kaydında fark gösterimi (O).** Kayıt "kim, ne zaman, hangi işlem" diyor; değişen alanların önceki ve yeni değeri yok.
46. **Belge eki (O) [todo].** Fatura PDF'i, irsaliye fotoğrafı için Supabase Storage.

## Arayüz ve kullanılabilirlik


48. **Mobil düzen (O).** Depo ve mal kabul ekranları sahada telefondan kullanılır. Tablolar dar ekranda kart görünümüne dönmeli.
49. **Kayıtlı filtre ve görünüm (D).** Tablolarda sütun gizleme var; seçilen filtre ve sıralama oturumlar arasında saklanmıyor.

## Test ve performans

50. **Frontend testleri ve paket bölme (Y) [todo].** Playwright ile en az üç uçtan uca senaryo (giriş, sipariş–teslimat–fatura, onay/ret) ve sayfa bazında `lazy()` ile kod bölme. 542 kB'lık tek paket ilk açılışı yavaşlatıyor; sunucu sayfalaması da aynı başlıkta ele alınabilir: backend sayfalıyor ama `data/live.ts` 100'erli sayfaları ardı ardına çekip filtrelemeyi tarayıcıda yapıyor.

## Önerilen sıra

Sunum ve teslim tarihine kadar en çok değer verecek olanlar, mevcut veriyle yapılabildiği için:

1. Cari ekstre ve yaşlandırma (1, 20)
2. KDV ve resmi tatil (22, 33)
3. Dönem kilidi (18)
4. Bildirim merkezi (42)
5. Türkçe arayüz (47)
6. Playwright testleri ve kod bölme (50)

Lot/seri, MRP ve çok para birimi veri modelini değiştirdiği için teslim sonrasına bırakılabilir.

## Uygulama durumu (9 Aralık 2026)

Doğrulama: backend 114/114 test (PostgreSQL dahil), Playwright 12/12 (masaüstü + mobil), `tsc` ve `vite build` temiz, bekleyen model değişikliği yok. Commit atılmadı.

**Yapıldı (48):** 1–17, 19–33, 35–50.

Notlar:

- **3 Satın alma talebi:** stok, üretim ve personel rolleri talep açar; satın alma açık talepleri seçip tek taslak siparişe çevirir (aynı ürün birleşir), sonra normal onay akışı işler. Talep sahibi yalnız kendi taleplerini görür.
- **5 İskonto:** müşteri kartında varsayılan iskonto (%0–50); satış siparişinde satır iskontosu buradan dolar. Müşteri grubuna özel fiyat listesi tablosu yok.
- **9 Alacak dekontu:** yalnız satış faturası için. Tek yevmiye fişi; mal depoya dönerse teslimat maliyetiyle stok ve SMM düzeltmesi aynı fişte. Alış iadesi dekontu yok.
- **11 Lot:** mal kabul ve sevkiyat satırında isteğe bağlı lot no; "Lot izleme" sekmesi bir lotun hangi tedarikçiden gelip hangi müşteriye gittiğini gösterir. Lot bazlı stok bakiyesi ve seri no takibi yok.
- **12 Raf:** ürün başına tek raf/göz kodu; stok tablosunda ve sevkiyat penceresinde görünür. Depo içi çoklu lokasyon bakiyesi yok.
- **16 Birim dönüşümü:** ürün kartında satın alma birimi ve çarpanı; satın alma siparişinde miktar ve fiyat koli üzerinden girilip stok birimine çevrilir.
- **17 Döviz:** siparişte para birimi (TRY/USD/EUR/GBP) ve sabit kur; satır fiyatı kurla TRY'ye çevrilip saklanır, sipariş detayında döviz toplamı görünür. Kur farkı (ödeme günü kuru) muhasebeleşmez.
- **19 Banka mutabakatı:** CSV okunur, tutar + tarih (±3 gün) ile eşleşir. Kayıt atmaz.
- **24 Bütçe:** hesap × ay bütçesi; "Bütçe–gerçekleşen" sekmesi fark ve kullanım oranı verir.
- **26 Masraf merkezi:** manuel yevmiye satırına masraf merkezi; rapor sekmesi merkez × hesap kırılımı verir. Otomatik fişler (fatura, sevkiyat) merkez taşımaz.
- **27 MRP:** reçete patlatma ekranda; yarı mamul için otomatik emir açılmaz.
- **29 İş istasyonu:** istasyon ve günlük kapasite; üretim emrine istasyon, planlanan başlangıç ve saat; 4 haftalık yük/kapasite tablosu (haftada 5 iş günü varsayımı).
- **30 Kalite kontrol:** tamamlanan üretim emrine "Geçti/Kaldı" kaydı (değiştirilemez tablo, "Kaldı" için not zorunlu). API mal kabul için de destekliyor; arayüzde mal kabul listesi canlı modda yüklenmediği için yalnız üretim tarafı var. Kalan sonuç stoğu kendiliğinden bloke etmez.
- **35 / 46 Belge eki:** fatura, sipariş ve personel kaydına dosya (PDF, görsel, TXT, CSV, DOCX, XLSX; en çok 2 MB). Dosya veritabanında tutulur (CV yüklemeleriyle aynı yöntem), Supabase Storage kullanılmadı. Erişim kaydın kendi yetkisine bağlı; personel dosyası indirmesi denetim kaydına yazılır. Silme pasife alır.
- **38 KVKK:** reddedilip süresi dolan başvurularda ad, e-posta, CV metni ve notlar silinir. Dosya satırı değişmez tabloda (`application_files`) kalır ama sunulmaz (410); fiziksel silme için o tablonun değişmezlik kuralına yönetici bakım adımı gerekir. `screening_results` içindeki eşleşme parçaları için de aynı karar gerekir.
- **39 Karbon:** katsayı ve kaynağı kullanıcı girer; uygulama hazır katsayı önermez.
- **43 İki aşamalı doğrulama:** "Hesap güvenliği" sayfasından doğrulama uygulaması (TOTP) eklenir; girişte kod istenir. `supabase/config.toml` içinde TOTP açıldı, **etkinleşmesi için Supabase'in yeniden başlatılması gerekir**. API tarafında `Erp:RequireMfaForPrivilegedRoles=true` yapılırsa yönetici ve muhasebe rolleri aal2 oturum olmadan korunan uçlara erişemez (varsayılan kapalı).
- **47 Türkçe arayüz:** üst çubuktaki TR/EN düğmesi; menü, sekme, tablo başlığı, buton, durum, form etiketi ve pencere başlıkları ortak bileşenlerde çevrilir. Sayfa içinde birleştirilen cümleler, açıklamalar ve hata mesajları İngilizce kalır; tam çeviri için metinlerin sözlüğe taşınması sürmeli.

**Yapılmadı:**

- **18 Dönem kapanışı:** kayıtlar bugünün tarihiyle atılıyor; geçmiş aya kayıt yolu yok. Kilit, geriye tarihli kayıt açılırsa eklenmeli.
- **34 Bordro:** demo kesinti kaldı. Gerçek SGK/gelir vergisi dilimleri mevzuat kaynağıyla eklenmeli; uydurma oran konmadı.
