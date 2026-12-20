import { useEffect, useRef, useState, type FormEvent } from "react";
import { Navigate, useLocation, useNavigate } from "react-router-dom";
import { ArrowLeft, ArrowRight, BriefcaseBusiness, Eye, EyeOff, Leaf, ServerOff, ShieldCheck, Sparkles } from "lucide-react";
import loginLogo from "@/assets/logo.png";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { ErrorNote } from "@/components/ui/kit";
import { Label } from "@/components/ui/label";
import { ROLE_LABELS } from "@/data/permissions";
import { PERSONAS } from "@/data/seed";
import type { Role } from "@/data/types";
import { DATA_MODE, useAuth } from "@/hooks/use-auth";
import { getSupabase } from "@/lib/supabase";

const GOOGLE_AUTH = DATA_MODE === "live" && import.meta.env.VITE_GOOGLE_AUTH === "true";
/** Where to go after sign-in: the page the user was sent away from (e.g. a link in an e-mail). */
function useReturnTo() {
  const state = useLocation().state as { from?: string } | null;
  return state?.from && state.from.startsWith("/") && !state.from.startsWith("//") ? state.from : "/";
}

const ROLE_SCOPE: Record<Role, string> = {
  admin: "Users, roles, master data",
  manager: "Approvals and all summaries",
  sales: "Customers and sales orders",
  purchasing: "Suppliers and purchasing",
  warehouse: "Deliveries, goods receipt, stock",
  finance: "Invoices, payments, accounting",
  production: "Recipes and production orders",
  hr: "Staff, leave, payroll draft",
  employee: "Own leave requests",
};

const HIGHLIGHTS = [
  { icon: ShieldCheck, title: "One transaction per action", text: "Stock, accounting and audit commit together or not at all." },
  { icon: Sparkles, title: "AI proposals you confirm", text: "Purchase drafts and leave requests are recorded only after you confirm them." },
  { icon: BriefcaseBusiness, title: "Explainable CV screening", text: "CVs are scored by weighted keywords with the reason shown; HR makes the decision." },
  { icon: Leaf, title: "Measured sustainability", text: "Energy per unit, with missing data never counted as zero." },
];

const FIELD_CLASS = "h-12 rounded-lg border-transparent bg-muted px-4 text-sm font-medium";

/** Authentication only changes here once backend sign-in is ready. Error messages are shown to the user. */
async function authenticate(
  identifier: string,
  password: string,
  signInLive: (email: string, password: string) => Promise<void>,
) {
  if (DATA_MODE !== "live") {
    await new Promise((resolve) => setTimeout(resolve, 400));
    throw new Error("Authentication is not connected yet. Continue with Demo to explore the system.");
  }
  if (!identifier.includes("@")) {
    throw new Error("Signing in with a username is not supported yet. Enter your email address.");
  }
  try {
    await signInLive(identifier, password);
  } catch {
    throw new Error("Sign-in failed. Check your credentials and the Supabase connection.");
  }
}

function LoginForm({ autoFocus, onDemo }: { autoFocus: boolean; onDemo: () => void }) {
  const { signInLive } = useAuth();
  const navigate = useNavigate();
  const returnTo = useReturnTo();
  const [identifier, setIdentifier] = useState("");
  const [password, setPassword] = useState("");
  const [showPassword, setShowPassword] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  async function handleSubmit(event: FormEvent) {
    event.preventDefault();
    const trimmedIdentifier = identifier.trim();
    if (!trimmedIdentifier || !password) {
      setError("Enter your username or email and your password.");
      return;
    }
    setBusy(true);
    setError(null);
    try {
      await authenticate(trimmedIdentifier, password, signInLive);
      navigate(returnTo, { replace: true });
    } catch (err) {
      setError((err as Error).message);
    } finally {
      setBusy(false);
    }
  }

  return (
    <form onSubmit={handleSubmit} noValidate className="mx-auto w-full max-w-md space-y-5">
      <h1 className="mb-8 text-center text-4xl font-semibold tracking-tight">Sign In</h1>
      {error && <ErrorNote>{error}</ErrorNote>}
      <div className="space-y-2">
        <Label htmlFor="identifier" className="text-[13px] font-semibold text-foreground/80">
          Username or email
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
        <Label htmlFor="password" className="text-[13px] font-semibold text-foreground/80">
          Password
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
            aria-label={showPassword ? "Hide password" : "Show password"}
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
          {busy ? "Signing in…" : "Sign In"}
        </Button>
        {GOOGLE_AUTH && (
          <Button
            type="button"
            variant="outline"
            size="lg"
            className="h-12 rounded-lg"
            disabled={busy}
            onClick={async () => {
              const supabase = await getSupabase();
              const { error: oauthError } = await supabase.auth.signInWithOAuth({ provider: "google", options: { redirectTo: window.location.origin + returnTo } });
              if (oauthError) setError("Google sign-in is not available. Check the Supabase Google provider settings.");
            }}
          >
            Google
          </Button>
        )}
        {/* In live mode the ERP API is the role source, so no demo session is offered. */}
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
  const returnTo = useReturnTo();
  const headingRef = useRef<HTMLHeadingElement>(null);

  useEffect(() => headingRef.current?.focus(), []);

  return (
    <>
      <Button type="button" variant="ghost" size="sm" className="mb-3 -ml-2" onClick={onBack}>
        <ArrowLeft className="size-4" aria-hidden />
        Back to sign in
      </Button>
      <h1 ref={headingRef} tabIndex={-1} className="text-xl font-semibold tracking-tight outline-none">
        Continue with a role
      </h1>
      <p className="mt-1 mb-5 text-[13px] text-muted-foreground">
        You are in demo mode. All records are synthetic and only kept in this browser tab.
      </p>
      <ul className="overflow-hidden rounded-lg border bg-card">
        {(Object.keys(PERSONAS) as Role[]).map((role) => (
          <li key={role} className="border-b last:border-b-0">
            <button
              type="button"
              className="group flex w-full items-center gap-3 px-4 py-2.5 text-left hover:bg-muted"
              onClick={() => {
                signInDemo(role);
                navigate(returnTo, { replace: true });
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
  const returnTo = useReturnTo();
  const [view, setView] = useState<"initial" | "form" | "demo">("initial");
  if (actor || liveEmail) return <Navigate to={returnTo} replace />;

  return (
    <div className="grid min-h-full grid-rows-[auto_1fr] lg:grid-cols-[minmax(0,5fr)_minmax(0,7fr)] lg:grid-rows-1">
      <aside className="relative flex flex-col justify-between overflow-hidden bg-side p-6 text-side-ink lg:p-10">
        <div aria-hidden className="pointer-events-none absolute -top-32 -right-32 size-96 rounded-full bg-primary/20 blur-3xl" />
        <div aria-hidden className="pointer-events-none absolute -bottom-40 -left-24 size-96 rounded-full bg-primary/10 blur-3xl" />
        <img src={loginLogo} alt="AI Assisted ERP" className="relative h-11 w-auto self-start lg:h-16" />
        <div className="animate-login-fade relative mt-8 hidden lg:block">
          <p className="max-w-md text-3xl leading-snug font-medium text-white">
            Orders, stock, finance and production on a single record.
          </p>
          <p className="mt-3 max-w-md text-[15px] leading-relaxed text-side-ink-2">
            An AI-assisted enterprise resource planning system for single-company, multi-warehouse businesses.
          </p>
          <ul className="mt-8 grid max-w-lg grid-cols-2 gap-3">
            {HIGHLIGHTS.map(({ icon: Icon, title, text }) => (
              <li key={title} className="rounded-lg border border-side-line bg-white/[0.03] p-3">
                <Icon className="mb-2 size-4 text-primary" aria-hidden />
                <p className="text-[13px] font-medium text-white">{title}</p>
                <p className="mt-0.5 text-xs leading-relaxed text-side-ink-2">{text}</p>
              </li>
            ))}
          </ul>
        </div>
        <p className="relative mt-8 hidden text-xs text-side-ink-2 lg:block">Graduation design project · all data shown is synthetic</p>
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

/** Shown in live mode when a Supabase session exists but ERP data could not be loaded. */
export function LiveModePage() {
  const { liveEmail, liveError, signOut, retry } = useAuth();
  return (
    <div className="flex h-full flex-col items-center justify-center p-6 text-center">
      <ServerOff className="mb-3 size-6 text-muted-foreground" aria-hidden />
      <h1 className="text-lg font-semibold">ERP data could not be loaded</h1>
      <p className="mt-1 max-w-md text-[13px] text-muted-foreground">
        You are signed in as {liveEmail}, but the ERP API did not respond or your account is not linked to an active ERP user.
      </p>
      {liveError && <p className="mt-3 max-w-md rounded-md bg-bad-soft px-3 py-2 text-[13px] text-bad">{liveError}</p>}
      <div className="mt-5 flex gap-2">
        <Button onClick={retry}>Try again</Button>
        <Button variant="outline" onClick={() => void signOut()}>
          Sign out
        </Button>
      </div>
    </div>
  );
}
