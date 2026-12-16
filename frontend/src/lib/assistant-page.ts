import { matchPath } from "react-router-dom";
import { apiCapabilities, apiIdOf } from "@/data/live";
import type { Permission } from "@/data/permissions";
import { LIVE } from "@/lib/mode";
import { NAV_GROUPS } from "@/lib/nav";

export interface AssistantPage {
  label: string;
  context: { page: string; tab?: string; recordId?: string };
  suggestions: string[];
}

const tabs: Record<string, Record<string, string>> = {
  "finance-reports": {
    receivables: "Receivables ageing", payables: "Payables ageing", cash: "Cash forecast",
    vat: "VAT", statements: "Income & balance sheet", budget: "Budget vs actual", costcenters: "Cost centers",
  },
  inventory: { balances: "Balances", movements: "Movement ledger" },
  catalog: { products: "Products", warehouses: "Warehouses" },
  invoices: { sales: "Sales", purchase: "Purchases" },
  accounting: { journal: "Journal", trial: "Trial balance" },
  production: { orders: "Orders", boms: "Recipes", report: "Consumption & scrap" },
  hr: { employees: "Staff", leave: "Leave requests", time: "Time & overtime", payroll: "Payroll draft" },
  sustainability: { indicators: "Indicators", observations: "Energy records", allocations: "Allocations", transport: "Transport" },
  "admin/audit": { audit: "Audit log", messages: "Outgoing messages" },
};

const starters: Record<string, string> = {
  "account/security": "Does my current session satisfy two-step verification?",
  "purchase-requests": "Show recent purchase requests I can access and their status.",
  "admin/permissions": "Which roles can approve purchases?",
  "finance-reports/receivables": "How much do customers owe us by overdue period?",
  "finance-reports/payables": "How much do we owe suppliers by overdue period?",
  "finance-reports/cash": "Summarize expected cash flow for the next 90 days.",
  "finance-reports/vat": "Summarize sales and purchase VAT after credit notes.",
  "finance-reports/statements": "Summarize posted balances by account type.",
  "finance-reports/budget": "Compare this month’s budget with actual postings.",
  "finance-reports/costcenters": "Which cost centers have the highest net debits?",
  dashboard: "Summarize the figures available on my dashboard.",
  "my-leave": "How many days of annual leave do I have left?",
  sales: "Show me some sales orders and their current status.",
  purchasing: "Which purchase orders can I see and what is their status?",
  partners: "Which partners are listed for my role?",
  "inventory/balances": "Which products are below their reorder level?",
  "inventory/movements": "What were the latest stock movements?",
  "catalog/products": "Show me some products and their reorder levels.",
  "catalog/warehouses": "What warehouses are listed here?",
  invoices: "Show me invoices on this tab with their outstanding amounts.",
  payments: "How much of the recorded payment total has been allocated?",
  "accounting/journal": "Summarize the most recent journal entries.",
  "accounting/trial": "Show me debit and credit balances by account.",
  "production/orders": "What is the status of recent production orders?",
  "production/boms": "How many recipes are active?",
  "production/report": "Compare planned, accepted and rejected quantities for recent batches.",
  "hr/employees": "How many active employees are there?",
  "hr/leave": "How many leave requests are pending?",
  "hr/time": "How many hours were recorded for each type of work?",
  "hr/payroll": "How many payroll drafts are there per period?",
  recruitment: "Which job postings are open and how many applications do they have?",
  sustainability: "Summarize the energy quantities I can see, by carrier and unit.",
  "sustainability/transport": "How much transport fuel has been recorded?",
  "sustainability/allocations": "How much energy has been allocated in each unit?",
  "admin/users": "How many user accounts are active or inactive?",
  "admin/audit/audit": "What happened in the audit log over the last seven days?",
  "admin/audit/messages": "How many outgoing messages are in each delivery status?",
};

const details: Record<string, { kind: string; question: string }> = {
  sales: { kind: "order", question: "What is the status of this sales order?" },
  purchasing: { kind: "order", question: "What is the status of this purchase order?" },
  invoices: { kind: "invoice", question: "How much is still outstanding on this invoice?" },
  production: { kind: "batch", question: "Compare planned and actual output for this production order." },
  recruitment: { kind: "posting", question: "How many applications does this job posting have?" },
};

export function assistantPage(path: string, search: string, can: (p: Permission) => boolean): AssistantPage | null {
  for (const item of NAV_GROUPS.flatMap(group => group.items)) {
    if (item.to === "/assistant" || (item.permission && !can(item.permission))) continue;
    const page = item.to.slice(1) || "dashboard";
    const detail = details[page];
    const record = detail && matchPath(item.to + "/:id", path);
    if (record?.params.id) {
      let code: string;
      try { code = decodeURIComponent(record.params.id); } catch { return null; }
      const id = detail.kind === "posting" ? code : apiIdOf(detail.kind, code);
      if (LIVE && (!id || !/^[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}$/i.test(id))) return null;
      return { context: { page, recordId: id ?? code }, label: item.label + " · " + (detail.kind === "posting" ? "Job posting" : code), suggestions: [detail.question] };
    }

    if (!matchPath(item.to, path)) continue;
    const sections = tabs[page];
    const tab = sections ? new URLSearchParams(search).get("tab") ?? Object.keys(sections)[0] : undefined;
    if (tab !== undefined && (!Object.hasOwn(sections, tab) || (page === "hr" && tab === "payroll" && !can("hr.salary")))) return null;
    const question = page === "my-leave" && LIVE && !apiCapabilities().has("hr.own")
      ? "What does the company policy say about requesting leave?"
      : starters[page + "/" + tab] ?? starters[page];
    return {
      label: tab ? item.label + " · " + sections[tab] : item.label,
      context: { page, tab },
      suggestions: [question ?? "Summarize the available records on this page."],
    };
  }
  return null;
}
