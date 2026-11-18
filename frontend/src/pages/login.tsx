import { useEffect, useRef, useState, type FormEvent } from "react";
import { Navigate, useNavigate } from "react-router-dom";
import { ArrowLeft, ArrowRight, Eye, EyeOff, ServerOff } from "lucide-react";
import loginLogo from "@/assets/logo.png";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { ErrorNote } from "@/components/ui/kit";
import { Label } from "@/components/ui/label";
import { ROLE_LABELS } from "@/data/permissions";
import { PERSONAS } from "@/data/seed";
import type { Role } from "@/data/types";
import { DATA_MODE, useAuth } from "@/hooks/use-auth";

const ROLE_SCOPE: Record<Role, string> = {
  admin: "Kullanıcılar, roller, tanımlar",
  manager: "Onaylar ve tüm özetler",
  sales: "Müşteri ve satış siparişleri",
  purchasing: "Tedarikçi ve satın alma",
  warehouse: "Teslimat, mal kabul, stok",
  finance: "Fatura, ödeme, muhasebe",
  production: "Reçete ve üretim emirleri",
  hr: "Personel, izin, bordro taslağı",
  employee: "Kendi izin talepleri",
};

const FIELD_CLASS = "h-12 rounded-lg border-transparent bg-muted px-4 text-sm";

/** Backend girişi hazır olduğunda kimlik doğrulama yalnızca burada değişir. Hata mesajları kullanıcıya gösterilir. */
async function authenticate(
  identifier: string,
  password: string,
  signInLive: (email: string, password: string) => Promise<void>,
) {
  if (DATA_MODE !== "live") {
    await new Promise((resolve) => setTimeout(resolve, 400));
    throw new Error("Kimlik doğrulama henüz bağlı değil. Sistemi görmek için Demo ile devam edin.");
  }
  if (!identifier.includes("@")) {
    throw new Error("Kullanıcı adıyla giriş henüz desteklenmiyor. E-posta adresinizi girin.");
  }
  try {
    await signInLive(identifier, password);
  } catch {
    throw new Error("Giriş yapılamadı. Bilgilerinizi ve Supabase bağlantısını kontrol edin.");
  }
}

function LoginForm({ autoFocus, onDemo }: { autoFocus: boolean; onDemo: () => void }) {
  const { signInLive } = useAuth();
  const navigate = useNavigate();
  const [identifier, setIdentifier] = useState("");
  const [password, setPassword] = useState("");
  const [showPassword, setShowPassword] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  async function handleSubmit(event: FormEvent) {
    event.preventDefault();
    const trimmedIdentifier = identifier.trim();
    if (!trimmedIdentifier || !password) {
      setError("Kullanıcı adı veya e-posta ile şifrenizi girin.");
      return;
    }
    setBusy(true);
    setError(null);
    try {
      await authenticate(trimmedIdentifier, password, signInLive);
      navigate("/", { replace: true });
    } catch (err) {
      setError((err as Error).message);
    } finally {
      setBusy(false);
    }
  }

  return (
    <form onSubmit={handleSubmit} noValidate className="mx-auto w-full max-w-md space-y-5">
      <h1 className="mb-8 text-center text-4xl font-semibold tracking-tight">Giriş Yap</h1>
      {error && <ErrorNote>{error}</ErrorNote>}
      <div className="space-y-2">
        <Label htmlFor="identifier" className="text-[13px] font-normal text-muted-foreground">
          Kullanıcı adı veya e-posta
        </Label>
        <Input
          id="identifier"
          type="text"
          required
          autoFocus={autoFocus}
          autoComplete="username"
          autoCapitalize="none"
          spellCheck={false}
          value={identifier}
          onChange={(e) => setIdentifier(e.target.value)}
          className={FIELD_CLASS}
        />
      </div>
      <div className="space-y-2">
        <Label htmlFor="password" className="text-[13px] font-normal text-muted-foreground">
          Şifre
        </Label>
        <div className="relative">
          <Input
            id="password"
            type={showPassword ? "text" : "password"}
            required
            autoComplete="current-password"
            value={password}
            onChange={(e) => setPassword(e.target.value)}
            className={`${FIELD_CLASS} pr-12`}
          />
          <button
            type="button"
            aria-label={showPassword ? "Gizle" : "Göster"}
            aria-pressed={showPassword}
            onClick={() => setShowPassword((shown) => !shown)}
            className="absolute inset-y-0 right-0 flex w-12 items-center justify-center rounded-r-lg text-muted-foreground hover:text-foreground"
          >
            {showPassword ? <EyeOff className="size-5" aria-hidden /> : <Eye className="size-5" aria-hidden />}
          </button>
        </div>
      </div>
      <div className="flex gap-2 pt-3">
        <Button type="submit" size="lg" className="h-12 flex-1 rounded-lg" disabled={busy}>
          {busy ? "Giriş yapılıyor…" : "Giriş Yap"}
        </Button>
        {/* Live modda rol kaynağı ERP API olduğu için demo oturumu açılmaz. */}
        {DATA_MODE === "demo" && (
          <Button type="button" variant="outline" size="lg" className="h-12 rounded-lg" disabled={busy} onClick={onDemo}>
            Demo
          </Button>
        )}
      </div>
    </form>
  );
}

function DemoRoles({ onBack }: { onBack: () => void }) {
  const { signInDemo } = useAuth();
  const navigate = useNavigate();
  const headingRef = useRef<HTMLHeadingElement>(null);

  useEffect(() => headingRef.current?.focus(), []);

  return (
    <>
      <Button type="button" variant="ghost" size="sm" className="mb-3 -ml-2" onClick={onBack}>
        <ArrowLeft className="size-4" aria-hidden />
        Girişe dön
      </Button>
      <h1 ref={headingRef} tabIndex={-1} className="text-xl font-semibold tracking-tight outline-none">
        Bir rolle devam edin
      </h1>
      <p className="mt-1 mb-5 text-[13px] text-muted-foreground">
        Demo modundasınız. Tüm kayıtlar sentetiktir ve yalnızca bu tarayıcı sekmesinde tutulur.
      </p>
      <ul className="overflow-hidden rounded-lg border bg-card">
        {(Object.keys(PERSONAS) as Role[]).map((role) => (
          <li key={role} className="border-b last:border-b-0">
            <button
              type="button"
              className="group flex w-full items-center gap-3 px-4 py-2.5 text-left hover:bg-muted"
              onClick={() => {
                signInDemo(role);
                navigate("/", { replace: true });
              }}
            >
              <span className="min-w-0 flex-1">
                <span className="block text-[13px] font-medium">{ROLE_LABELS[role]}</span>
                <span className="block truncate text-xs text-muted-foreground">{ROLE_SCOPE[role]}</span>
              </span>
              <ArrowRight className="size-4 text-muted-foreground group-hover:text-primary" aria-hidden />
            </button>
          </li>
        ))}
      </ul>
    </>
  );
}

export function LoginPage() {
  const { actor, liveEmail } = useAuth();
  const [view, setView] = useState<"initial" | "form" | "demo">("initial");
  if (actor || liveEmail) return <Navigate to="/" replace />;

  return (
    <div className="grid min-h-full grid-rows-[auto_1fr] lg:grid-cols-[minmax(0,5fr)_minmax(0,7fr)] lg:grid-rows-1">
      <aside className="flex flex-col justify-between bg-side p-6 text-side-ink lg:p-10">
        <img src={loginLogo} alt="AI Assisted ERP" className="h-11 w-auto self-start lg:h-16" />
        <div className="animate-login-fade mt-8 hidden lg:block">
          <p className="max-w-md text-3xl leading-snug font-medium text-white">
            Sipariş, stok, finans ve üretim aynı kayıt üzerinde.
          </p>
          <p className="mt-3 max-w-md text-[15px] leading-relaxed text-side-ink-2">
            Tek şirket, çok depolu işletmeler için yapay zekâ destekli kurumsal kaynak planlama sistemi.
          </p>
        </div>
      </aside>
      <main className="flex items-center justify-center bg-card p-5 sm:p-10">
        <div className="w-full max-w-lg">
          {view === "demo" ? (
            <DemoRoles onBack={() => setView("form")} />
          ) : (
            <LoginForm autoFocus={view === "form"} onDemo={() => setView("demo")} />
          )}
        </div>
      </main>
    </div>
  );
}

export function LiveModePage() {
  const { liveEmail, signOut } = useAuth();
  return (
    <div className="flex h-full flex-col items-center justify-center p-6 text-center">
      <ServerOff className="mb-3 size-6 text-muted-foreground" aria-hidden />
      <h1 className="text-lg font-semibold">ERP API henüz hazır değil</h1>
      <p className="mt-1 max-w-md text-[13px] text-muted-foreground">
        {liveEmail} olarak giriş yaptınız, ancak rol ve iş verisi sağlayan backend uçları henüz bulunmuyor. Ekranları
        görmek için demo modunu kullanın.
      </p>
      <Button variant="outline" className="mt-5" onClick={() => void signOut()}>
        Çıkış yap
      </Button>
    </div>
  );
}
