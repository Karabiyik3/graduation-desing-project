import { useEffect, useState, type ReactNode } from "react";
import { NavLink, Outlet, useLocation, useNavigate } from "react-router-dom";
import * as Dropdown from "@radix-ui/react-dropdown-menu";
import { ChevronsUpDown, FlaskConical, LogOut, Menu, Moon, PanelLeftClose, PanelLeftOpen, Sun, X } from "lucide-react";
import { Button } from "@/components/ui/button";
import { ROLE_LABELS } from "@/data/permissions";
import { PERSONAS } from "@/data/seed";
import type { Role } from "@/data/types";
import { useActor, useAuth } from "@/hooks/use-auth";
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

function SidebarContent({ collapsed, onNavigate, groups }: { collapsed: boolean; onNavigate?: () => void; groups: typeof NAV_GROUPS }) {
  return (
    <nav aria-label="Ana menü" className="flex-1 overflow-y-auto px-2 py-3">
      {groups.map((group) => {
        const items = group.items;
        if (items.length === 0) return null;
        return (
          <div key={group.label} className="mb-4">
            {!collapsed && (
              <p className="mb-1 px-2.5 text-[11px] font-medium text-side-ink-2">{group.label}</p>
            )}
            {items.map((item) => (
              <NavLink
                key={item.to}
                to={item.to}
                end={item.to === "/"}
                onClick={onNavigate}
                title={collapsed ? item.label : undefined}
                aria-label={item.label}
                className={({ isActive }) =>
                  cn(
                    "mb-0.5 flex h-8 items-center gap-2.5 rounded-md px-2.5 text-[13px] hover:bg-side-hover hover:text-white",
                    isActive && "bg-side-active font-medium text-white",
                    collapsed && "justify-center px-0",
                  )
                }
              >
                <item.icon className="size-4 shrink-0" aria-hidden />
                {!collapsed && <span className="truncate">{item.label}</span>}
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
          <span className="block text-[13px] leading-tight font-medium">{actor.name}</span>
          <span className="block text-[11px] leading-tight text-muted-foreground">{ROLE_LABELS[actor.role]}</span>
        </span>
        <ChevronsUpDown className="size-3.5 text-muted-foreground" aria-hidden />
      </Dropdown.Trigger>
      <Dropdown.Portal>
        <Dropdown.Content align="end" sideOffset={6} className="z-50 w-60 rounded-md border bg-card p-1 shadow-lg">
          <Dropdown.Label className="px-2 py-1 text-[11px] text-muted-foreground">Demo rolünü değiştir</Dropdown.Label>
          {(Object.keys(PERSONAS) as Role[]).map((role) => (
            <Dropdown.Item
              key={role}
              className={itemClass}
              onSelect={() => {
                signInDemo(role);
                navigate("/");
              }}
            >
              {ROLE_LABELS[role]}
              {role === actor.role && <span className="text-[11px] text-primary">Seçili</span>}
            </Dropdown.Item>
          ))}
          <Dropdown.Separator className="my-1 h-px bg-border" />
          <Dropdown.Item className={itemClass} onSelect={() => void signOut()}>
            Çıkış yap
            <LogOut className="size-3.5" aria-hidden />
          </Dropdown.Item>
        </Dropdown.Content>
      </Dropdown.Portal>
    </Dropdown.Root>
  );
}

export function AppLayout({ live, children }: { live?: { groups: typeof NAV_GROUPS; name: string; roles: string[] }; children?: ReactNode }) {
  const { can, signOut } = useAuth();
  const groups = live?.groups ?? NAV_GROUPS.map(group => ({ ...group, items: group.items.filter(item => !item.permission || can(item.permission)) }));
  const [collapsed, setCollapsed] = useState(false);
  const [drawer, setDrawer] = useState(false);
  const { theme, toggle } = useTheme();
  const location = useLocation();

  useEffect(() => {
    document.getElementById("main")?.scrollTo(0, 0);
  }, [location.pathname]);

  return (
    <div className="flex h-full overflow-hidden">
      <aside className={cn("hidden shrink-0 flex-col bg-side text-side-ink lg:flex", collapsed ? "w-14" : "w-56")}>
        <div className={cn("flex h-13 items-center border-b border-side-line text-white", collapsed ? "justify-center" : "px-4")}>
          <Logo compact={collapsed} />
        </div>
        <SidebarContent groups={groups} collapsed={collapsed} />
        <button
          type="button"
          aria-label={collapsed ? "Menüyü genişlet" : "Menüyü daralt"}
          onClick={() => setCollapsed(!collapsed)}
          className="flex h-10 items-center justify-center border-t border-side-line hover:bg-side-hover"
        >
          {collapsed ? <PanelLeftOpen className="size-4" /> : <PanelLeftClose className="size-4" />}
        </button>
      </aside>

      {drawer && (
        <div className="fixed inset-0 z-40 lg:hidden">
          <button type="button" aria-label="Menüyü kapat" className="absolute inset-0 bg-black/50" onClick={() => setDrawer(false)} />
          <aside className="absolute inset-y-0 left-0 flex w-64 flex-col bg-side text-side-ink">
            <div className="flex h-13 items-center justify-between border-b border-side-line px-4 text-white">
              <Logo />
              <button type="button" aria-label="Menüyü kapat" onClick={() => setDrawer(false)}>
                <X className="size-4" />
              </button>
            </div>
            <SidebarContent groups={groups} collapsed={false} onNavigate={() => setDrawer(false)} />
          </aside>
        </div>
      )}

      <div className="flex min-w-0 flex-1 flex-col">
        <header className="flex h-13 shrink-0 items-center gap-2 border-b bg-card px-3 sm:px-5">
          <Button variant="ghost" size="icon" className="lg:hidden" aria-label="Menüyü aç" onClick={() => setDrawer(true)}>
            <Menu />
          </Button>
          {live ? <span className="text-sm text-muted-foreground">Yerel ERP</span> : <span
            className="inline-flex items-center gap-1.5 rounded bg-warn-soft px-2 py-1 text-xs font-medium text-warn"
            title="Kayıtlar tarayıcı belleğinde tutulur, sayfa yenilenince başa döner. Backend bağlı değildir."
          >
            <FlaskConical className="size-3.5" aria-hidden />
            Demo veri
            <span className="hidden font-normal md:inline">· sayfa yenilenince sıfırlanır</span>
          </span>}
          <div className="ml-auto flex items-center gap-1">
            <Button variant="ghost" size="icon" aria-label={theme === "dark" ? "Açık tema" : "Koyu tema"} onClick={toggle}>
              {theme === "dark" ? <Sun /> : <Moon />}
            </Button>
            {live ? <>
              <span className="text-right text-xs">{live.name}<br />{live.roles.join(" · ")}</span>
              <Button variant="ghost" aria-label="Çıkış yap" onClick={() => void signOut()}><LogOut /></Button>
            </> : <RoleSwitcher />}
          </div>
        </header>
        <main id="main" className="flex-1 overflow-y-auto">
          <div className="mx-auto max-w-[1280px] px-4 py-5 sm:px-6">
            {children ?? <Outlet />}
          </div>
        </main>
      </div>
    </div>
  );
}
