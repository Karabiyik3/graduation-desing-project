import { Bot, FileText, SendHorizontal, ShieldCheck } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card, CardHeader } from "@/components/ui/card";
import { Input } from "@/components/ui/input";
import { Badge, PageHeader } from "@/components/ui/kit";

const READ_TOOLS = ["Stok durumu", "Malzeme ihtiyacı", "İzin verilen finans özeti", "Kişisel izin bilgisi", "Enerji göstergeleri"];
const WRITE_ACTIONS = ["Satın alma taslağı oluşturma", "Kendi izin talebini oluşturma"];

/** S09 hazır olana kadar yanıt üretmez; sahte AI sonucu gösterilmez. */
export function AssistantPage() {
  return (
    <>
      <PageHeader title="AI Asistan" description="Belgelere ve yetkili ERP verisine dayalı yanıtlar için ayrılan alan." actions={<Badge tone="warn">Servis bağlı değil</Badge>} />
      <div className="grid gap-4 lg:grid-cols-[minmax(0,1fr)_300px]">
        <Card className="flex min-h-[420px] flex-col">
          <div className="flex flex-1 flex-col items-center justify-center p-6 text-center">
            <Bot className="mb-3 size-6 text-muted-foreground" aria-hidden />
            <p className="text-sm font-medium">Asistan henüz kullanılamıyor</p>
            <p className="mt-1 max-w-sm text-[13px] text-muted-foreground">
              Knowledge and AI modülü bağlandığında sorularınız burada yanıtlanacak. O zamana kadar örnek yanıt üretilmez.
            </p>
          </div>
          <form className="flex gap-2 border-t p-3" onSubmit={(e) => e.preventDefault()}>
            <Input aria-label="Soru" disabled placeholder="Servis bağlandığında etkinleşir" />
            <Button type="submit" size="icon" disabled aria-label="Gönder"><SendHorizontal /></Button>
          </form>
        </Card>
        <div className="space-y-4">
          <Card>
            <CardHeader title={<span className="flex items-center gap-1.5"><FileText className="size-4" aria-hidden />Okuyabileceği veriler</span>} description="Her çağrıda güncel yetkiniz denetlenir." />
            <ul className="space-y-1.5 p-4 text-[13px]">{READ_TOOLS.map((item) => <li key={item}>{item}</li>)}</ul>
          </Card>
          <Card>
            <CardHeader title={<span className="flex items-center gap-1.5"><ShieldCheck className="size-4" aria-hidden />Önerebileceği işlemler</span>} description="Onayınız olmadan kayıt oluşmaz." />
            <ul className="space-y-1.5 p-4 text-[13px]">{WRITE_ACTIONS.map((item) => <li key={item}>{item}</li>)}</ul>
          </Card>
        </div>
      </div>
    </>
  );
}
