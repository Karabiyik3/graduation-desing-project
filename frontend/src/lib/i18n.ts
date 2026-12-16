import { Children, useSyncExternalStore, type ReactNode } from "react";

/** Interface language. Shared components translate their own labels; text built inside a page stays in English. */
export type Lang = "en" | "tr";
const KEY = "erp.lang";

let lang: Lang = (() => {
  try {
    return localStorage.getItem(KEY) === "tr" ? "tr" : "en";
  } catch {
    return "en";
  }
})();
const listeners = new Set<() => void>();

export function setLang(next: Lang) {
  lang = next;
  try {
    localStorage.setItem(KEY, next);
  } catch {
    /* The choice then lasts only for this page. */
  }
  document.documentElement.lang = next;
  listeners.forEach((fn) => fn());
}
export const getLang = () => lang;
export const useLang = () =>
  useSyncExternalStore(
    (fn) => {
      listeners.add(fn);
      return () => listeners.delete(fn);
    },
    () => lang,
  );

const TR: Record<string, string> = {
  // Navigation and pages
  General: "Genel", Dashboard: "Pano", "My leave": "İzinlerim", "AI assistant": "Yapay zekâ asistanı", "Account security": "Hesap güvenliği",
  Commerce: "Ticaret", Sales: "Satış", "Sales Orders": "Satış siparişleri", Purchasing: "Satın alma", "Purchase requests": "Satın alma talepleri", Partners: "Cariler",
  Inventory: "Stok", "Stock levels": "Stok durumu", "Products & warehouses": "Ürünler ve depolar", Finance: "Finans", Invoices: "Faturalar", Payments: "Ödemeler",
  Accounting: "Muhasebe", Reports: "Raporlar", "Financial reports": "Finansal raporlar", Operations: "Operasyon", Production: "Üretim", "Human resources": "İnsan kaynakları",
  Recruitment: "İşe alım", Sustainability: "Sürdürülebilirlik", Administration: "Yönetim", Users: "Kullanıcılar", Permissions: "Yetkiler", "Audit log": "Denetim kaydı",
  // Tabs and section titles
  Products: "Ürünler", Warehouses: "Depolar", Balances: "Bakiyeler", "Movement ledger": "Hareket defteri", "Stock ageing": "Stok yaşlandırma", Reorder: "Yeniden sipariş",
  "Purchase prices": "Alış fiyatları", "Lot trace": "Lot izleme", "Receivables ageing": "Alacak yaşlandırma", "Payables ageing": "Borç yaşlandırma", "Cash forecast": "Nakit tahmini",
  VAT: "KDV", "Income & balance sheet": "Gelir tablosu ve bilanço", "Budget vs actual": "Bütçe–gerçekleşen", "Cost centers": "Masraf merkezleri", "Cost center": "Masraf merkezi",
  Orders: "Emirler", Recipes: "Reçeteler", "Consumption & scrap": "Tüketim ve fire", "Order cost": "Emir maliyeti", "Work centers": "İş istasyonları", "Work center": "İş istasyonu",
  Staff: "Personel", "Leave calendar": "İzin takvimi", "Leave requests": "İzin talepleri", "Time & overtime": "Mesai ve fazla mesai", "Payroll draft": "Bordro taslağı",
  "Bank reconciliation": "Banka mutabakatı", "Monthly trend": "Aylık trend", "Quality inspection": "Kalite kontrol", Lines: "Satırlar", Files: "Dosyalar",
  "Material requirements": "Malzeme ihtiyacı", "Actual consumption": "Gerçekleşen tüketim", "Sub-assembly requirements": "Yarı mamul ihtiyacı", "Account statement": "Cari ekstre",
  "Trial balance": "Mizan", "Income statement": "Gelir tablosu", "Balance sheet": "Bilanço", "Payment allocations": "Ödeme eşleştirmeleri", "Credit notes": "Alacak dekontları",
  "Recent activity": "Son işlemler", "Pending work": "Bekleyen işler", "Exchange rates": "Döviz kurları", "Role permissions": "Rol yetkileri", "Authenticator app": "Doğrulama uygulaması",
  // Buttons
  Save: "Kaydet", Cancel: "Vazgeç", Close: "Kapat", Create: "Oluştur", Edit: "Düzenle", Remove: "Kaldır", Add: "Ekle", Confirm: "Onayla", Approve: "Onayla", Reject: "Reddet",
  "Add line": "Satır ekle", "New request": "Yeni talep", "New partner": "Yeni cari", "New employee": "Yeni personel", "New recipe": "Yeni reçete", "New work center": "Yeni iş istasyonu",
  "Production order": "Üretim emri", "New order": "Yeni sipariş", "New draft": "Yeni taslak", "New product": "Yeni ürün", "New warehouse": "Yeni depo", "New entry": "Yeni kayıt",
  "Cancel order": "Siparişi iptal et", "Convert to order": "Siparişe dönüştür", "Return goods": "Mal iadesi", "Submit for approval": "Onaya gönder", "Issue invoice": "Fatura kes",
  Delivery: "Sevkiyat", "Goods receipt": "Mal kabul", "Print / PDF": "Yazdır / PDF", "Complete production": "Üretimi tamamla", "Issue credit note": "Alacak dekontu kes",
  "Attach file": "Dosya ekle", Record: "Kaydet", Trace: "İzle", "Turn on": "Aç", "Sign out": "Çıkış yap", "Try again": "Tekrar dene", "Stock count": "Stok sayımı",
  "Stock movement": "Stok hareketi", "Scan code": "Kod okut", "Create draft": "Taslak oluştur", "Create order": "Emir oluştur", "Save entry": "Kaydı kaydet",
  "Request leave": "İzin iste", "Submit request": "Talebi gönder", "Upload CVs": "CV yükle", "Rescreen all": "Hepsini yeniden puanla", "Save score": "Puanı kaydet",
  "Delete old personal data": "Eski kişisel verileri sil", Anonymize: "Anonimleştir", Allocate: "Eşleştir", Shortlist: "Kısa listeye al", "Mark as hired": "İşe alındı",
  // Table headers and fields
  No: "No", Code: "Kod", Name: "Ad", Product: "Ürün", Warehouse: "Depo", Quantity: "Miktar", Date: "Tarih", Status: "Durum", Amount: "Tutar",
  "Amount (incl. VAT)": "Tutar (KDV dahil)", Partner: "Cari", Customer: "Müşteri", Supplier: "Tedarikçi", Type: "Tür", Total: "Toplam", Net: "Net", Note: "Not", Reason: "Gerekçe",
  Description: "Açıklama", Account: "Hesap", Debit: "Borç", Credit: "Alacak", Balance: "Bakiye", Budget: "Bütçe", Actual: "Gerçekleşen", Variance: "Fark", Used: "Kullanım",
  "Unit price": "Birim fiyat", "Unit cost": "Birim maliyet", Unit: "Birim", "On hand": "Eldeki", Reserved: "Rezerve", Available: "Kullanılabilir", "Avg. cost": "Ort. maliyet",
  Value: "Değer", Alert: "Uyarı", Bin: "Raf", City: "Şehir", "Tax no": "Vergi no", Terms: "Vade", "Credit limit": "Kredi limiti", Discount: "İskonto", Department: "Departman",
  Title: "Unvan", "Full name": "Ad soyad", "Staff no": "Sicil no", "Hire date": "İşe giriş", "Leave left": "Kalan izin", "Gross salary": "Brüt maaş", Employee: "Personel",
  Order: "Sipariş", Invoiced: "Faturalanan", "To invoice": "Faturalanacak", Planned: "Planlanan", "Planned start": "Planlanan başlangıç", "Planned hours": "Planlanan saat",
  Material: "Malzeme", Materials: "Malzemeler", Required: "Gereken", Shortage: "Eksik", "In stock": "Stokta", "Planned cost": "Planlanan maliyet", "Scrap reason": "Fire nedeni",
  "Scrap cost": "Fire maliyeti", "Good / scrap": "Sağlam / fire", "Finished good": "Mamul", "Finished Good": "Mamul", Recipe: "Reçete", Components: "Bileşenler", Version: "Sürüm",
  "Requested by": "Talep eden", Result: "Sonuç", "Hours / day": "Saat / gün", "Hours per day": "Günlük saat", Movement: "Hareket", File: "Dosya", Email: "E-posta",
  Candidate: "Aday", Score: "Puan", Match: "Eşleşme", Recommendation: "Öneri", Interview: "Mülakat", "Int. score": "Mülakat puanı", Uploaded: "Yüklendi", Text: "Metin",
  Outstanding: "Açık bakiye", Paid: "Ödenen", Due: "Vade", Period: "Dönem", Source: "Kaynak", User: "Kullanıcı", Role: "Rol", Action: "İşlem", Actions: "İşlemler", Outcome: "Sonuç",
  Detail: "Ayrıntı", "Reorder level": "Yeniden sipariş seviyesi", "Sale price": "Satış fiyatı", "Purchase unit": "Satın alma birimi", Stock: "Stok", "Days idle": "Hareketsiz gün",
  "Last movement": "Son hareket", "Last price": "Son fiyat", "Last order": "Son sipariş", Lowest: "En düşük", Highest: "En yüksek", Delivered: "Teslim edilen", Received: "Alınan",
  "To deliver": "Teslim edilecek", "To receive": "Alınacak", "Created by": "Oluşturan", Hours: "Saat", Overtime: "Fazla mesai",
  // Statuses
  Active: "Aktif", Inactive: "Pasif", Draft: "Taslak", Quote: "Teklif", "Pending Approval": "Onay bekliyor", Pending: "Bekliyor", Approved: "Onaylandı", Rejected: "Reddedildi",
  Partial: "Kısmi", Completed: "Tamamlandı", Cancelled: "İptal", Expired: "Süresi doldu", Open: "Açık", Ordered: "Siparişe dönüştü", Passed: "Geçti", Failed: "Kaldı",
  Receipt: "Mal kabul", "Partially Paid": "Kısmen ödendi", Overdue: "Vadesi geçti", Posted: "Kayıtlı", Reversed: "Ters kayıt yapıldı", Reversal: "Ters kayıt", Success: "Başarılı",
  Measured: "Ölçülen", Estimated: "Tahmini", Unknown: "Bilinmiyor", Return: "İade", Confirmed: "Onaylandı", New: "Yeni", Screened: "Puanlandı", Shortlisted: "Kısa listede", Hired: "İşe alındı",
  // Empty states
  "No records found": "Kayıt bulunamadı", "No records yet": "Henüz kayıt yok", "No files": "Dosya yok", "No purchase requests": "Satın alma talebi yok", "No completed orders": "Tamamlanmış emir yok",
  "No work centers yet": "Henüz iş istasyonu yok", "Order not found": "Sipariş bulunamadı", "Invoice not found": "Fatura bulunamadı", "Page not found": "Sayfa bulunamadı",
};

/** Turkish for a known English label; anything else is returned unchanged. */
export function t(text: string): string {
  return lang === "tr" ? (TR[text] ?? text) : text;
}

/** Translates a string node, or the plain-string parts of a node list; elements are left alone. */
export function tn(node: ReactNode): ReactNode {
  if (lang !== "tr") return node;
  if (typeof node === "string") return t(node);
  if (Array.isArray(node)) return Children.map(node, (child) => (typeof child === "string" && child.trim() ? child.replace(child.trim(), t(child.trim())) : child));
  return node;
}
