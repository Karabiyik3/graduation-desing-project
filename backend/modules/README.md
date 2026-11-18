# Yusuf modül sınırları

Bu dizin sorumluluk belgeleridir. Çalışan servisler tek ASP.NET Core host içinde `backend/src/YusufErp.Api/Modules`, kimlik kodu `Identity`, ortak komut/HTTP kodu `Platform`, EF modeli ve migration `Persistence` altındadır. Sözleşmeler framework bağımsız `YusufErp.Contracts/Erp` içindedir.

Business coordinator, Inventory ve Finance aynı scoped context/transaction kullanır; alt servis bağımsız commit yapmaz. DI tek hostta kurulur. API listeleri DTO/projeksiyon döndürür. S01 frontend ve S09 AI uygulaması bulunmaz. S09 yazma sözleşmesi gelene kadar tipli AI yazma adaptörleri kapalıdır.

Doğrulanan işler ve bağımlılıklar: `docs/PROGRESS.md`.
