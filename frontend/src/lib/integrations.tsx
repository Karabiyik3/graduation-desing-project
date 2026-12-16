import { useEffect, useState } from "react";
import * as Dropdown from "@radix-ui/react-dropdown-menu";
import { CalendarPlus } from "lucide-react";
import { Button } from "@/components/ui/button";
import { api } from "@/lib/api";
import { LIVE } from "@/lib/mode";

export interface IntegrationStatus {
  email: boolean;
  google: boolean;
  chatWebhook: boolean;
  exchangeRates: boolean;
  weeklyDigest: boolean;
}

let status: Promise<IntegrationStatus | null> | null = null;

/** Server-side integration switches (live mode only; demo mode has none). Loaded once per page load. */
export function useIntegrations() {
  const [value, setValue] = useState<IntegrationStatus | null>(null);
  useEffect(() => {
    if (!LIVE) return;
    status ??= api.get<IntegrationStatus>("/v1/integrations/status").catch(() => null);
    void status.then(setValue);
  }, []);
  return value;
}

export interface CalendarEvent {
  title: string;
  details: string;
  /** ISO date (all-day, inclusive last day in `end`) or ISO date-time in UTC. */
  start: string;
  end: string;
  allDay?: boolean;
  location?: string;
}

const compact = (iso: string) => iso.replace(/[-:]/g, "").replace(/\.\d+/, "");
const nextDay = (day: string) => {
  const d = new Date(`${day}T12:00:00Z`);
  d.setUTCDate(d.getUTCDate() + 1);
  return d.toISOString().slice(0, 10);
};
const escape = (text: string) => text.replace(/\\/g, "\\\\").replace(/;/g, "\;").replace(/,/g, "\\,").replace(/\n/g, "\\n");

function range(event: CalendarEvent) {
  return event.allDay
    ? [compact(event.start.slice(0, 10)), compact(nextDay(event.end.slice(0, 10)))]
    : [compact(new Date(event.start).toISOString()), compact(new Date(event.end).toISOString())];
}

export function googleCalendarUrl(event: CalendarEvent) {
  const [start, end] = range(event);
  const params = new URLSearchParams({ action: "TEMPLATE", text: event.title, dates: `${start}/${end}`, details: event.details });
  if (event.location) params.set("location", event.location);
  return `https://calendar.google.com/calendar/render?${params}`;
}

export function downloadIcs(event: CalendarEvent) {
  const [start, end] = range(event);
  const when = event.allDay ? `DTSTART;VALUE=DATE:${start}\r\nDTEND;VALUE=DATE:${end}` : `DTSTART:${start}\r\nDTEND:${end}`;
  const lines = [
    "BEGIN:VCALENDAR", "VERSION:2.0", "PRODID:-//AI Assisted ERP//EN", "BEGIN:VEVENT",
    `UID:${crypto.randomUUID()}@erp.invalid`, `DTSTAMP:${compact(new Date().toISOString())}`, when,
    `SUMMARY:${escape(event.title)}`, `DESCRIPTION:${escape(event.details)}`, ...(event.location ? [`LOCATION:${escape(event.location)}`] : []),
    "END:VEVENT", "END:VCALENDAR",
  ];
  const url = URL.createObjectURL(new Blob([lines.join("\r\n") + "\r\n"], { type: "text/calendar;charset=utf-8" }));
  Object.assign(document.createElement("a"), { href: url, download: `${event.title.toLowerCase().replace(/[^a-z0-9]+/g, "-")}.ics` }).click();
  URL.revokeObjectURL(url);
}

/** "Add to calendar": Google Calendar in a new tab, or an .ics file for Outlook / Apple Calendar. */
export function AddToCalendar({ event, label = "Add to calendar" }: { event: CalendarEvent; label?: string }) {
  const item = "flex cursor-pointer items-center rounded px-2 py-1.5 text-[13px] outline-none data-[highlighted]:bg-muted";
  return (
    <Dropdown.Root>
      <Dropdown.Trigger asChild>
        <Button size="sm" variant="ghost" onClick={(e) => e.stopPropagation()}>
          <CalendarPlus />
          {label}
        </Button>
      </Dropdown.Trigger>
      <Dropdown.Portal>
        <Dropdown.Content align="end" sideOffset={4} className="z-50 w-52 rounded-md border bg-card p-1 shadow-lg" onClick={(e) => e.stopPropagation()}>
          <Dropdown.Item className={item} onSelect={() => window.open(googleCalendarUrl(event), "_blank", "noopener")}>Google Calendar</Dropdown.Item>
          <Dropdown.Item className={item} onSelect={() => downloadIcs(event)}>Outlook / Apple (.ics)</Dropdown.Item>
        </Dropdown.Content>
      </Dropdown.Portal>
    </Dropdown.Root>
  );
}
