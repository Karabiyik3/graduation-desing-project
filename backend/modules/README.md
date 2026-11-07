# Yusuf'un modülleri

Bu dizin iş servislerinin sınırlarını ayırır; henüz ERP iş servisi uygulanmadı. Her modülün kodu kendi dizininde, yalnızca gerekli sözleşmeler ortak `YusufErp.Contracts` assembly'sinde yer alacak. API/DI kayıtları tek hostta yapılır.

| Dizin | Sorumluluk | Sonraki adım |
|---|---|---|
| IdentityAccess | S02 token doğrulama, actor ve ERP rolleri | B02 |
| Commerce | S03 partner/sipariş, satın alma kararı, teslimat/mal kabulü | B05 |
| Inventory | S04 ürün/depo, hareket/bakiye ve değerleme | B04 |
| Finance | S05 demo fatura/ödeme ve muhasebe | B05 |
| Production | S06 tek seviyeli reçete ve üretim | B06 |
| HumanResources | S07 personel, kişisel izin, mesai ve demo bordro | B07 |
| Sustainability | S08 enerji/nakliye girdileri ve göstergeler | B08 |
| Platform | S10 ortak transaction, audit, idempotency ve tipli adaptörler | B03/B09 |

S01 Web Client ve S09 Knowledge/AI bu dizine dahil değildir. Uygulanmamış modüllerin adına endpoint veya örnek iş sonucu eklenmez.
