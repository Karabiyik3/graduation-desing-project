import { Suspense, useEffect, useRef, useState } from "react";
import { setLang, t, useLang } from "@/lib/i18n";
import { Link, NavLink, Outlet, useLocation, useNavigate } from "react-router-dom";
import * as Dropdown from "@radix-ui/react-dropdown-menu";
import { Bell, Bot, ChevronRight, ChevronsUpDown, DatabaseZap, FlaskConical, LogOut, Menu, Moon, PanelLeftClose, PanelLeftOpen, Search, Sun, X } from "lucide-react";
import { PageAssistantChat } from "@/pages/assistant";
import { assistantPage } from "@/lib/assistant-page";
import { CommandPalette } from "@/components/layout/command-palette";
import { useTasks } from "@/hooks/use-tasks";
import { Button } from "@/components/ui/button";
import { apiCapabilities } from "@/data/live";
import { ROLE_LABELS } from "@/data/permissions";
import { PERSONAS } from "@/data/seed";
import type { Role } from "@/data/types";
import { useActor, useAuth } from "@/hooks/use-auth";
import { LIVE } from "@/lib/mode";
import { NAV_GROUPS } from "@/lib/nav";
import { useTheme } from "@/lib/theme";
import { cn } from "@/lib/utils";
import logoMark from "@/assets/logo-mark.png";
import logo from "@/assets/logo.png";

function Logo({ compact }: { compact?: boolean }) {
  return compact ? (
    <img src={logoMark} alt="AI Assisted ERP" className="size-8 shrink-0" />
  ) : (
    <img src={logo} alt="AI Assisted ERP" className="h-9 w-auto shrink-0" />
  );
}

function SidebarContent({ collapsed, onNavigate }: { collapsed: boolean; onNavigate?: () => void }) {
  const { can } = useActor();
  return (
    <nav aria-label="Main menu" className="flex-1 overflow-y-auto px-2 py-3">
      {NAV_GROUPS.map((group) => {
        const items = group.items.filter((item) => !item.permission || can(item.permission));
        if (items.length === 0) return null;
        return (
          <div key={group.label} className="mb-4">
            {!collapsed && (
              <p className="mb-1 px-2.5 text-[11px] font-semibold text-side-ink-2">{t(group.label)}</p>
            )}
            {items.map((item) => (
              <NavLink
                key={item.to}
                to={item.to}
                end={item.to === "/"}
                onClick={onNavigate}
                title={collapsed ? t(item.label) : undefined}
                aria-label={t(item.label)}
                className={({ isActive }) =>
                  cn(
                    "mb-0.5 flex h-8 items-center gap-2.5 rounded-md px-2.5 text-[13px] font-medium hover:bg-side-hover hover:text-white",
                    isActive && "bg-side-active font-semibold text-white",
                    collapsed && "justify-center px-0",
                  )
                }
              >
                <item.icon className="size-4 shrink-0" aria-hidden />
                {!collapsed && <span className="truncate">{t(item.label)}</span>}
              </NavLink>
            ))}
          </div>
        );
      })}
    </nav>
  );
}

function RoleSwitcher() {
  const { actor } = useActor();
  const { signInDemo, signOut } = useAuth();
  const navigate = useNavigate();
  const initials = actor.name.split(" ").map((part) => part[0]).join("").slice(0, 2);
  const itemClass = "flex cursor-pointer items-center justify-between gap-4 rounded px-2 py-1.5 text-[13px] outline-none data-[highlighted]:bg-muted";
  return (
    <Dropdown.Root>
      <Dropdown.Trigger className="flex items-center gap-2 rounded-md px-1.5 py-1 text-left hover:bg-muted">
        <span className="flex size-7 items-center justify-center rounded-full bg-primary-soft text-[11px] font-semibold text-on-primary-soft">
          {initials}
        </span>
        <span className="hidden sm:block">
          <span className="block text-[13px] leading-tight font-semibold">{actor.name}</span>
          <span className="block text-[11px] leading-tight text-muted-foreground">{ROLE_LABELS[actor.role]}</span>
        </span>
        <ChevronsUpDown className="size-3.5 text-muted-foreground" aria-hidden />
      </Dropdown.Trigger>
      <Dropdown.Portal>
        <Dropdown.Content align="end" sideOffset={6} className="z-50 w-60 rounded-md border bg-card p-1 shadow-lg">
          {!LIVE && <Dropdown.Label className="px-2 py-1 text-[11px] text-muted-foreground">Switch demo role</Dropdown.Label>}
          {(LIVE ? [] : (Object.keys(PERSONAS) as Role[])).map((role) => (
            <Dropdown.Item
              key={role}
              className={itemClass}
              onSelect={() => {
                signInDemo(role);
                navigate("/");
              }}
            >
              {ROLE_LABELS[role]}
              {role === actor.role && <span className="text-[11px] text-primary">Selected</span>}
            </Dropdown.Item>
          ))}
          <Dropdown.Separator className="my-1 h-px bg-border" />
          <Dropdown.Item className={itemClass} onSelect={() => void signOut()}>
            Sign out
            <LogOut className="size-3.5" aria-hidden />
          </Dropdown.Item>
        </Dropdown.Content>
      </Dropdown.Portal>
    </Dropdown.Root>
  );
}

function Notifications() {
  const tasks = useTasks();
  return (
    <Dropdown.Root>
      <Dropdown.Trigger asChild>
        <Button variant="ghost" size="icon" className="relative" aria-label={tasks.length ? `${tasks.length} pending items` : "No pending items"}>
          <Bell />
          {tasks.length > 0 && (
            <span className="absolute top-1 right-1 flex min-w-4 items-center justify-center rounded-full bg-bad px-1 text-[10px] leading-4 font-semibold text-white">
              {tasks.length > 9 ? "9+" : tasks.length}
            </span>
          )}
        </Button>
      </Dropdown.Trigger>
      <Dropdown.Portal>
        <Dropdown.Content align="end" sideOffset={6} className="z-50 w-80 overflow-hidden rounded-md border bg-card shadow-lg">
          <p className="border-b px-3 py-2 text-xs font-medium">Waiting for you</p>
          {tasks.length === 0 ? (
            <p className="px-3 py-6 text-center text-[13px] text-muted-foreground">You're all caught up.</p>
          ) : (
            <div className="max-h-80 overflow-y-auto p-1">
              {tasks.map((task) => (
                <Dropdown.Item key={task.label} asChild>
                  <Link to={task.to} className="flex items-center gap-2 rounded px-2 py-2 text-[13px] outline-none data-[highlighted]:bg-muted">
                    <span className="min-w-0 flex-1 truncate">{task.label}</span>
                    <span className="shrink-0 text-xs text-muted-foreground">{task.detail}</span>
                    <ChevronRight className="size-3.5 shrink-0 text-muted-foreground" aria-hidden />
                  </Link>
                </Dropdown.Item>
              ))}
            </div>
          )}
        </Dropdown.Content>
      </Dropdown.Portal>
    </Dropdown.Root>
  );
}

export function AppLayout() {
  const [searching, setSearching] = useState(false);
  const [collapsed, setCollapsed] = useState(false);
  const [drawer, setDrawer] = useState(false);
  const { theme, toggle } = useTheme();
  const location = useLocation();
  const { actor, can, liveEmail } = useAuth();
  const page = assistantPage(location.pathname, location.search, can);
  const pageKey = JSON.stringify([liveEmail, actor?.role, actor?.employeeId, [...apiCapabilities()].sort(), page?.context]);
  const [assistantOpen, setAssistantOpen] = useState(false);
  const [visitedPage, setVisitedPage] = useState("");
  const toggleRef = useRef<HTMLButtonElement>(null);
  const closeRef = useRef<HTMLButtonElement>(null);
  const hasPage = page !== null;
  const showingAssistant = assistantOpen && hasPage;

  useEffect(() => {
    if (!hasPage) setAssistantOpen(false);
    if (showingAssistant) {
      setVisitedPage(pageKey);
      closeRef.current?.focus();
    }
  }, [hasPage, pageKey, showingAssistant]);

  function closeAssistant() {
    setAssistantOpen(false);
    toggleRef.current?.focus();
  }
  const lang = useLang();

  useEffect(() => {
    document.getElementById("main")?.scrollTo(0, 0);
  }, [location.pathname]);

  useEffect(() => {
    const onKey = (event: KeyboardEvent) => {
      if ((event.metaKey || event.ctrlKey) && event.key.toLowerCase() === "k") {
        event.preventDefault();
        setSearching((open) => !open);
      }
    };
    window.addEventListener("keydown", onKey);
    return () => window.removeEventListener("keydown", onKey);
  }, []);

  return (
    <div className="flex h-full overflow-hidden print:block print:h-auto print:overflow-visible">
      <aside className={cn("hidden shrink-0 flex-col bg-side text-side-ink lg:flex print:hidden", collapsed ? "w-14" : "w-56")}>
        <div className={cn("flex h-13 items-center border-b border-side-line text-white", collapsed ? "justify-center" : "px-4")}>
          <Logo compact={collapsed} />
        </div>
        <SidebarContent collapsed={collapsed} />
        <button
          type="button"
          aria-label={collapsed ? "Expand menu" : "Collapse menu"}
          onClick={() => setCollapsed(!collapsed)}
          className="flex h-10 items-center justify-center border-t border-side-line hover:bg-side-hover"
        >
          {collapsed ? <PanelLeftOpen className="size-4" /> : <PanelLeftClose className="size-4" />}
        </button>
      </aside>

      {drawer && (
        <div className="fixed inset-0 z-40 lg:hidden">
          <button type="button" aria-label="Close menu" className="absolute inset-0 bg-black/50" onClick={() => setDrawer(false)} />
          <aside className="absolute inset-y-0 left-0 flex w-64 flex-col bg-side text-side-ink">
            <div className="flex h-13 items-center justify-between border-b border-side-line px-4 text-white">
              <Logo />
              <button type="button" aria-label="Close menu" onClick={() => setDrawer(false)}>
                <X className="size-4" />
              </button>
            </div>
            <SidebarContent collapsed={false} onNavigate={() => setDrawer(false)} />
          </aside>
        </div>
      )}

      <div className="flex min-w-0 flex-1 flex-col">
        <header className="flex h-13 shrink-0 items-center gap-2 border-b bg-card px-3 sm:px-5 print:hidden">
          <Button variant="ghost" size="icon" className="lg:hidden" aria-label="Open menu" onClick={() => setDrawer(true)}>
            <Menu />
          </Button>
          {LIVE ? (
            <span
              className="inline-flex items-center gap-1.5 rounded bg-ok-soft px-2 py-1 text-xs font-medium text-ok"
              title="Records are read and written through the ERP API. Permissions and business rules are enforced by the backend."
            >
              <DatabaseZap className="size-3.5" aria-hidden />
              Live data
            </span>
          ) : (
            <span
              className="inline-flex items-center gap-1.5 rounded bg-warn-soft px-2 py-1 text-xs font-medium text-warn"
              title="Records are kept in browser memory and reset when the page reloads. No backend is connected."
            >
              <FlaskConical className="size-3.5" aria-hidden />
              Demo data
              <span className="hidden font-normal md:inline">· resets on page reload</span>
            </span>
          )}
          <button
            type="button"
            onClick={() => setSearching(true)}
            className="ml-2 hidden h-8 w-64 items-center gap-2 rounded-md border bg-muted/50 px-2.5 text-[13px] text-muted-foreground hover:border-input md:flex"
          >
            <Search className="size-3.5" aria-hidden />
            Search…
            <kbd className="ml-auto rounded border px-1 text-[10px]">⌘K</kbd>
          </button>
          <div className="ml-auto flex items-center gap-1">
            <Button variant="ghost" size="icon" className="md:hidden" aria-label="Search" onClick={() => setSearching(true)}>
              <Search />
            </Button>
            {page && (
              <Button ref={toggleRef} size="sm" variant="outline" aria-label="Ask about this page" aria-expanded={showingAssistant}
                aria-controls="page-assistant" title="Ask about this page" onClick={() => setAssistantOpen(!showingAssistant)}>
                <Bot /><span className="hidden sm:inline">Ask AI</span>
              </Button>
            )}
            <Notifications />
            <Button variant="ghost" size="sm" aria-label={lang === "tr" ? "Switch to English" : "Türkçeye geç"} onClick={() => setLang(lang === "tr" ? "en" : "tr")}>
              {lang === "tr" ? "EN" : "TR"}
            </Button>
            <Button variant="ghost" size="icon" aria-label={theme === "dark" ? "Light theme" : "Dark theme"} onClick={toggle}>
              {theme === "dark" ? <Sun /> : <Moon />}
            </Button>
            <RoleSwitcher />
          </div>
        </header>
        <div className="flex min-h-0 flex-1 print:block">
          <main id="main" className={cn("min-w-0 flex-1 overflow-y-auto print:block print:overflow-visible", showingAssistant && "hidden md:block")}>
            <div key={`${lang}:${location.pathname}`} className="animate-page-in mx-auto max-w-[1280px] px-4 py-5 sm:px-6">
              <Suspense fallback={<p role="status" className="py-10 text-center text-[13px] text-muted-foreground">Loading…</p>}>
                <Outlet />
              </Suspense>
            </div>
          </main>
          {page && (
            <aside id="page-assistant" aria-label="Page assistant" onKeyDown={e => { if (e.key === "Escape") closeAssistant(); }}
              className={cn("min-h-0 w-full min-w-0 shrink-0 flex-col border-l bg-card md:w-[min(40%,26rem)] print:hidden", showingAssistant ? "flex" : "hidden")}>
              <div className="flex items-center justify-between border-b px-4 py-2">
                <h2 className="text-sm font-semibold">Page assistant</h2>
                <Button ref={closeRef} size="icon" variant="ghost" aria-label="Close page assistant" onClick={closeAssistant}><X /></Button>
              </div>
              {(showingAssistant || visitedPage === pageKey) && (LIVE
                ? <PageAssistantChat key={pageKey} page={page} />
                : <p className="p-4 text-sm text-muted-foreground">Connect the workspace to the ERP API to ask about {page.label}.</p>)}
            </aside>
          )}
        </div>
        <CommandPalette open={searching} onOpenChange={setSearching} />
      </div>
    </div>
  );
}
