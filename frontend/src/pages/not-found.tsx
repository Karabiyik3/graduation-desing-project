import { Link } from "react-router-dom";
import { ArrowLeft, Lock } from "lucide-react";
import { Button } from "@/components/ui/button";

function Message({ title, text, icon }: { title: string; text: string; icon?: React.ReactNode }) {
  return (
    <div className="flex flex-col items-center py-20 text-center">
      {icon}
      <h1 className="text-lg font-semibold">{title}</h1>
      <p className="mt-1 text-[13px] text-muted-foreground">{text}</p>
      <Button asChild variant="outline" className="mt-5">
        <Link to="/">
          <ArrowLeft />
          Panele dön
        </Link>
      </Button>
    </div>
  );
}

export function NotFoundPage() {
  return <Message title="Sayfa bulunamadı" text="Aradığınız kayıt veya sayfa mevcut değil." />;
}

export function ForbiddenPage() {
  return (
    <Message
      title="Bu ekran için yetkiniz yok"
      text="Erişim gerekiyorsa sistem yöneticinize başvurun."
      icon={<Lock className="mb-3 size-5 text-muted-foreground" aria-hidden />}
    />
  );
}
