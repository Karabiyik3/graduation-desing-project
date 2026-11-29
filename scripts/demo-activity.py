#!/usr/bin/env python3
"""Synthetic demo activity through the normal local ERP API (forecast, anomaly and AI demos need history).

Runs once against the local API with the synthetic accounts in .local/demo-accounts.json. Every write goes
through the regular commands, so stock, journals, permissions and idempotency rules apply. Each part is skipped
when its marker exists: supplier SUP-ALFA for commerce/production/energy, posting "DEMO Warehouse analyst" for
recruitment. Usage: python3 scripts/demo-activity.py [api-url]
"""
import json
import sys
import uuid
import urllib.error
import urllib.request
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
API = sys.argv[1] if len(sys.argv) > 1 else "http://127.0.0.1:5080"
ACCOUNTS = {a["Role"]: a for a in json.loads((ROOT / ".local/demo-accounts.json").read_text(encoding="utf-8"))}
TOKENS = {}


def request(method, path, role, body=None):
    headers = {"Content-Type": "application/json"}
    if role:
        headers["Authorization"] = "Bearer " + token(role)
    data = None if body is None else json.dumps(body).encode()
    req = urllib.request.Request(API + path, data, headers, method=method)
    try:
        with urllib.request.urlopen(req, timeout=60) as response:
            text = response.read().decode()
            return json.loads(text) if text else None
    except urllib.error.HTTPError as error:
        sys.exit(f"{method} {path} ({role}) -> {error.code}: {error.read().decode()[:300]}")


def token(role):
    if role not in TOKENS:
        import time
        account = ACCOUNTS[role]
        body = json.dumps({"email": account["Email"], "password": account["Password"]}).encode()
        for attempt in range(8):
            req = urllib.request.Request(API + "/api/development/token", body, {"Content-Type": "application/json"}, method="POST")
            try:
                with urllib.request.urlopen(req, timeout=60) as response:
                    TOKENS[role] = json.loads(response.read().decode())["accessToken"]
                    break
            except urllib.error.HTTPError as error:
                # The local sign-in route is rate limited; wait and retry instead of failing half way.
                if error.code != 429 or attempt == 7:
                    sys.exit(f"sign-in ({role}) -> {error.code}: {error.read().decode()[:200]}")
                time.sleep(15)
    return TOKENS[role]


def command(role, path, data):
    return request("POST", path, role, {"requestId": str(uuid.uuid4()), "data": data})


def get(role, path):
    return request("GET", path, role)


def by_code(items, code):
    return next(x for x in items if x["code"] == code)


SYNTHETIC_CVS = [
    ("Demo Candidate Ada", "ada.txt", "Synthetic CV. Six years as a warehouse analyst. Built daily SQL reports for stock levels and reorder planning. "
                                      "Advanced Excel and Power BI dashboards. Fluent English."),
    ("Demo Candidate Bora", "bora.txt", "Synthetic CV. Logistics coordinator for three years. Managed shipments and supplier calls. "
                                        "Basic Excel. Some exposure to SQL queries during a course."),
    ("Demo Candidate Cem", "cem.txt", "Synthetic CV. Pastry chef with eight years in bakeries. Menu planning, food safety and team leadership."),
]


def recruitment():
    """Synthetic posting with three synthetic CVs for the B20c demo; skipped when the posting exists."""
    import base64
    postings = get("HR Officer", "/api/v1/job-postings?pageSize=100")["items"]
    if any(p["title"] == "DEMO Warehouse analyst" for p in postings):
        print("Demo recruitment already exists; nothing written.")
        return
    posting = command("HR Officer", "/api/v1/job-postings", {
        "title": "DEMO Warehouse analyst", "status": "Open", "minScore": 40,
        "description": "Synthetic posting. We need a warehouse analyst who writes SQL reports on stock and builds Excel or Power BI dashboards. "
                       "Experience with reorder planning is a plus. English is required for supplier communication.",
        "keywords": [{"keyword": "SQL", "synonyms": [], "weight": 5, "required": True}, {"keyword": "Excel", "synonyms": [], "weight": 3, "required": False}]})
    for name, file_name, text in SYNTHETIC_CVS:
        command("HR Officer", f"/api/v1/job-postings/{posting['id']}/applications",
                {"candidateName": name, "email": None, "fileName": file_name, "contentBase64": base64.b64encode(text.encode()).decode()})
    print("Synthetic demo recruitment written: 1 posting, 3 CVs.")


def commerce():
    partners = get("Purchasing Officer", "/api/v1/partners?pageSize=100")["items"]
    if any(p["code"] == "SUP-ALFA" for p in partners):
        print("Demo activity already exists (SUP-ALFA found); nothing written.")
        return
    products = get("Warehouse Officer", "/api/v1/products?pageSize=100")["items"]
    warehouses = get("Warehouse Officer", "/api/v1/warehouses?pageSize=100")["items"]
    accounts = get("Accountant", "/api/v1/accounts")
    raw, finished = by_code(products, "DEMO-RAW")["id"], by_code(products, "DEMO-FINISHED")["id"]
    wa = by_code(warehouses, "DEMO-A")["id"]
    bank, opening = by_code(accounts, "BANK")["id"], by_code(accounts, "OPENING_CLEARING")["id"]

    # Opening bank balance so payments do not drive cash negative.
    command("Accountant", "/api/v1/journals", {"reference": "DEMO-OPENING", "reason": "Synthetic opening bank balance",
                                               "lines": [{"accountId": bank, "debit": 10000, "credit": 0}, {"accountId": opening, "debit": 0, "credit": 10000}]})

    def partner(role, kind, code, name, city, term):
        return command(role, "/api/v1/partners", {"kind": kind, "code": code, "name": name, "contact": "synthetic", "city": city, "paymentTermDays": term})["id"]

    alfa = partner("Purchasing Officer", "Supplier", "SUP-ALFA", "Alfa Synthetic Materials", "Istanbul", 30)
    beta = partner("Purchasing Officer", "Supplier", "SUP-BETA", "Beta Synthetic Supply", "Izmir", 60)
    delta = partner("Sales Officer", "Customer", "CUS-DELTA", "Delta Synthetic Retail", "Ankara", 30)
    omega = partner("Sales Officer", "Customer", "CUS-OMEGA", "Omega Synthetic Trade", "Bursa", 45)

    def purchase(number, supplier, quantity, price, receive=True, invoice=True, pay=0.0):
        order = command("Purchasing Officer", "/api/v1/orders", {"number": number, "kind": "Purchase", "partnerId": supplier,
                                                                  "lines": [{"productId": raw, "quantity": quantity, "unitPrice": price, "demoTaxRate": 0.2}]})
        order = command("Purchasing Officer", f"/api/v1/purchase-orders/{order['id']}/submit", {"expectedVersion": order["version"]})
        if not receive:
            return order
        order = command("Manager", f"/api/v1/purchase-orders/{order['id']}/decision", {"expectedVersion": order["version"], "approve": True, "reason": "Synthetic approval"})
        line = get("Purchasing Officer", f"/api/v1/orders/{order['id']}")["lines"][0]
        receipt = command("Warehouse Officer", f"/api/v1/purchase-orders/{order['id']}/receipts",
                          {"expectedVersion": order["version"], "warehouseId": wa, "lines": [{"orderLineId": line["id"], "quantity": quantity}]})
        if invoice:
            inv = command("Accountant", "/api/v1/invoices", {"number": number.replace("PO", "PINV"), "kind": "Purchase", "partnerId": supplier, "orderId": order["id"],
                                                             "receiptId": receipt["id"], "expectedSourceVersion": receipt["orderVersion"],
                                                             "lines": [{"productId": raw, "quantity": quantity, "unitPrice": price, "demoTaxRate": 0.2}]})
            if pay:
                command("Accountant", "/api/v1/payments", {"partnerId": supplier, "cashAccountId": bank, "amount": pay, "allocations": [{"invoiceId": inv["id"], "amount": pay}]})
        return order

    purchase("DEMO-PO-001", alfa, 120, 10, pay=720)
    purchase("DEMO-PO-002", beta, 50, 10.5)
    purchase("DEMO-PO-004", beta, 50, 10.5)            # same supplier and total as PO-002: possible duplicate invoice
    purchase("DEMO-PO-003", alfa, 20, 19, receive=False)  # unusual price, waiting for approval

    recipe = command("Production Planner", "/api/v1/recipes", {"productId": finished, "version": "1.0", "laborPerUnit": 5, "overheadPerUnit": 2,
                                                               "components": [{"productId": raw, "quantityPerUnit": 2}]})
    plan = command("Production Planner", "/api/v1/production-orders", {"number": "DEMO-MO-001", "recipeId": recipe["id"], "warehouseId": wa, "quantity": 60})
    command("Production Planner", f"/api/v1/production-orders/{plan['id']}/completion",
            {"expectedVersion": plan["version"], "accepted": 57, "rejected": 3, "consumption": [{"productId": raw, "quantity": 130}]})  # planned 120: extra scrap

    def sale(number, customer, quantity, price, pay=0.0):
        order = command("Sales Officer", "/api/v1/orders", {"number": number, "kind": "Sales", "partnerId": customer,
                                                             "lines": [{"productId": finished, "quantity": quantity, "unitPrice": price, "demoTaxRate": 0.2}]})
        line = get("Sales Officer", f"/api/v1/orders/{order['id']}")["lines"][0]
        delivery = command("Warehouse Officer", f"/api/v1/sales-orders/{order['id']}/deliveries",
                           {"expectedVersion": order["version"], "warehouseId": wa, "lines": [{"orderLineId": line["id"], "quantity": quantity}]})
        inv = command("Accountant", "/api/v1/invoices", {"number": number.replace("SO", "SINV"), "kind": "Sale", "partnerId": customer, "orderId": order["id"],
                                                         "receiptId": None, "expectedSourceVersion": delivery["orderVersion"],
                                                         "lines": [{"productId": finished, "quantity": quantity, "unitPrice": price, "demoTaxRate": 0.2}]})
        if pay:
            command("Accountant", "/api/v1/payments", {"partnerId": customer, "cashAccountId": bank, "amount": pay, "allocations": [{"invoiceId": inv["id"], "amount": pay}]})

    sale("DEMO-SO-001", delta, 40, 40)
    sale("DEMO-SO-002", omega, 10, 42, pay=504)

    from datetime import datetime, timedelta, timezone
    end = datetime.now(timezone.utc).replace(microsecond=0)
    start = end - timedelta(days=1)
    command("Production Planner", "/api/v1/energy/observations", {
        "carrier": "Electricity", "unit": "kWh", "startAt": start.isoformat(), "endAt": end.isoformat(), "evidenceStatus": "Measured", "quantity": 180,
        "openingReading": None, "closingReading": None, "sourceKey": "DEMO-METER-1", "sourceMetadata": "Synthetic batch meter", "supersedesId": None,
        "expectedSourceVersion": None, "factorId": None, "allocations": [{"productionOrderId": plan["id"], "warehouseId": None, "legId": None, "quantity": 180, "basis": "Batch meter"}]})
    command("Warehouse Officer", "/api/v1/energy/observations", {
        "carrier": "Electricity", "unit": "kWh", "startAt": start.isoformat(), "endAt": end.isoformat(), "evidenceStatus": "Unknown", "quantity": None,
        "openingReading": None, "closingReading": None, "sourceKey": "DEMO-WH-UNKNOWN", "sourceMetadata": "Missing synthetic warehouse reading", "supersedesId": None,
        "expectedSourceVersion": None, "factorId": None, "allocations": [{"productionOrderId": None, "warehouseId": wa, "legId": None, "quantity": 0, "basis": "Warehouse scope"}]})
    print("Synthetic demo activity written: 2 suppliers, 2 customers, 4 purchase orders, 1 recipe, 1 production batch, 2 sales, 2 energy records.")


# ---------------------------------------------------------------- extended dataset (marker product DEMO-BOLT)

class Ids:
    """Codes -> ids loaded once the base dataset exists."""

    def __init__(self):
        self.products = {p["code"]: p["id"] for p in get("Warehouse Officer", "/api/v1/products?pageSize=100")["items"]}
        self.warehouses = {w["code"]: w["id"] for w in get("Warehouse Officer", "/api/v1/warehouses?pageSize=100")["items"]}
        self.partners = {p["code"]: p["id"] for p in get("Purchasing Officer", "/api/v1/partners?pageSize=100")["items"]}
        self.partners.update({p["code"]: p["id"] for p in get("Sales Officer", "/api/v1/partners?pageSize=100")["items"]})
        self.bank = by_code(get("Accountant", "/api/v1/accounts"), "BANK")["id"]


def buy(ids, number, supplier, product, quantity, price, warehouse="DEMO-A", stage="paid", pay=None):
    """stage: draft | submitted | received (approved + received + invoiced) | paid."""
    line = {"productId": ids.products[product], "quantity": quantity, "unitPrice": price, "demoTaxRate": 0.2}
    order = command("Purchasing Officer", "/api/v1/orders", {"number": number, "kind": "Purchase", "partnerId": ids.partners[supplier], "lines": [line]})
    if stage == "draft":
        return
    order = command("Purchasing Officer", f"/api/v1/purchase-orders/{order['id']}/submit", {"expectedVersion": order["version"]})
    if stage == "submitted":
        return
    order = command("Manager", f"/api/v1/purchase-orders/{order['id']}/decision", {"expectedVersion": order["version"], "approve": True, "reason": "Synthetic approval"})
    order_line = get("Purchasing Officer", f"/api/v1/orders/{order['id']}")["lines"][0]
    receipt = command("Warehouse Officer", f"/api/v1/purchase-orders/{order['id']}/receipts",
                      {"expectedVersion": order["version"], "warehouseId": ids.warehouses[warehouse], "lines": [{"orderLineId": order_line["id"], "quantity": quantity}]})
    invoice = command("Accountant", "/api/v1/invoices", {"number": number.replace("PO", "PINV"), "kind": "Purchase", "partnerId": ids.partners[supplier],
                                                         "orderId": order["id"], "receiptId": receipt["id"], "expectedSourceVersion": receipt["orderVersion"], "lines": [line]})
    amount = invoice["total"] if stage == "paid" and pay is None else pay
    if amount:
        command("Accountant", "/api/v1/payments", {"partnerId": ids.partners[supplier], "cashAccountId": ids.bank, "amount": amount,
                                                   "allocations": [{"invoiceId": invoice["id"], "amount": amount}]})


def sell(ids, number, customer, product, quantity, price, paid=False, quote=False):
    line = {"productId": ids.products[product], "quantity": quantity, "unitPrice": price, "demoTaxRate": 0.2}
    order = command("Sales Officer", "/api/v1/orders", {"number": number, "kind": "Sales", "partnerId": ids.partners[customer], "lines": [line], "quote": quote})
    if quote:
        return
    order_line = get("Sales Officer", f"/api/v1/orders/{order['id']}")["lines"][0]
    delivery = command("Warehouse Officer", f"/api/v1/sales-orders/{order['id']}/deliveries",
                       {"expectedVersion": order["version"], "warehouseId": ids.warehouses["DEMO-A"], "lines": [{"orderLineId": order_line["id"], "quantity": quantity}]})
    invoice = command("Accountant", "/api/v1/invoices", {"number": number.replace("SO", "SINV"), "kind": "Sale", "partnerId": ids.partners[customer],
                                                         "orderId": order["id"], "receiptId": None, "expectedSourceVersion": delivery["orderVersion"], "lines": [line]})
    if paid:
        command("Accountant", "/api/v1/payments", {"partnerId": ids.partners[customer], "cashAccountId": ids.bank, "amount": invoice["total"],
                                                   "allocations": [{"invoiceId": invoice["id"], "amount": invoice["total"]}]})


def extended():
    """More products, recipes, transfers, sales, quotes, HR and a second posting, all synthetic."""
    import base64
    from datetime import date, datetime, timedelta, timezone
    products = get("Warehouse Officer", "/api/v1/products?pageSize=100")["items"]
    if any(p["code"] == "DEMO-BOLT" for p in products):
        print("Extended demo data already exists (DEMO-BOLT found); nothing written.")
        return

    for code, name, unit, reorder, price in [("DEMO-BOLT", "Synthetic steel bolt", "pcs", 300, 2.5), ("DEMO-PANEL", "Synthetic wood panel", "pcs", 20, 35),
                                             ("DEMO-PAINT", "Synthetic paint", "L", 25, 12), ("DEMO-CHAIR", "Synthetic chair", "pcs", 5, 120),
                                             ("DEMO-TABLE", "Synthetic table", "pcs", 3, 260)]:
        command("Warehouse Officer", "/api/v1/products", {"code": code, "name": name, "unit": unit, "reorderLevel": reorder, "salePrice": price})
    command("Purchasing Officer", "/api/v1/partners", {"kind": "Supplier", "code": "SUP-GAMA", "name": "Gama Synthetic Hardware", "contact": "synthetic", "city": "Kocaeli", "paymentTermDays": 45})
    command("Sales Officer", "/api/v1/partners", {"kind": "Customer", "code": "CUS-SIGMA", "name": "Sigma Synthetic Offices", "contact": "synthetic", "city": "Antalya", "paymentTermDays": 60})
    command("Sales Officer", "/api/v1/partners", {"kind": "Customer", "code": "CUS-TAU", "name": "Tau Synthetic Cafe", "contact": "synthetic", "city": "Eskisehir", "paymentTermDays": 15})
    ids = Ids()

    buy(ids, "DEMO-PO-005", "SUP-GAMA", "DEMO-BOLT", 1000, 0.8)                               # paid in full
    buy(ids, "DEMO-PO-006", "SUP-ALFA", "DEMO-PANEL", 80, 18, stage="received")              # open payable
    buy(ids, "DEMO-PO-007", "SUP-BETA", "DEMO-PAINT", 120, 6, warehouse="DEMO-B", pay=432)   # half paid
    buy(ids, "DEMO-PO-008", "SUP-ALFA", "DEMO-PANEL", 30, 19, stage="submitted")             # waits for the manager
    buy(ids, "DEMO-PO-009", "SUP-GAMA", "DEMO-BOLT", 500, 0.85, stage="draft")
    command("Warehouse Officer", "/api/v1/stock-movements", {"kind": "Transfer", "warehouseId": ids.warehouses["DEMO-B"], "targetWarehouseId": ids.warehouses["DEMO-A"],
                                                             "lines": [{"productId": ids.products["DEMO-PAINT"], "quantity": 60}], "reason": "Synthetic paint transfer to production"})

    chair = command("Production Planner", "/api/v1/recipes", {"productId": ids.products["DEMO-CHAIR"], "version": "1.0", "laborPerUnit": 15, "overheadPerUnit": 4, "components": [
        {"productId": ids.products["DEMO-PANEL"], "quantityPerUnit": 1}, {"productId": ids.products["DEMO-BOLT"], "quantityPerUnit": 8},
        {"productId": ids.products["DEMO-PAINT"], "quantityPerUnit": 0.5}]})
    table = command("Production Planner", "/api/v1/recipes", {"productId": ids.products["DEMO-TABLE"], "version": "1.0", "laborPerUnit": 25, "overheadPerUnit": 6, "components": [
        {"productId": ids.products["DEMO-PANEL"], "quantityPerUnit": 2}, {"productId": ids.products["DEMO-BOLT"], "quantityPerUnit": 12},
        {"productId": ids.products["DEMO-PAINT"], "quantityPerUnit": 1}]})
    batch = command("Production Planner", "/api/v1/production-orders", {"number": "DEMO-MO-002", "recipeId": chair["id"], "warehouseId": ids.warehouses["DEMO-A"], "quantity": 30})
    command("Production Planner", f"/api/v1/production-orders/{batch['id']}/completion", {"expectedVersion": batch["version"], "accepted": 29, "rejected": 1, "consumption": [
        {"productId": ids.products["DEMO-PANEL"], "quantity": 30}, {"productId": ids.products["DEMO-BOLT"], "quantity": 240}, {"productId": ids.products["DEMO-PAINT"], "quantity": 15}]})
    command("Production Planner", "/api/v1/production-orders", {"number": "DEMO-MO-003", "recipeId": table["id"], "warehouseId": ids.warehouses["DEMO-A"], "quantity": 10})

    sell(ids, "DEMO-SO-003", "CUS-SIGMA", "DEMO-CHAIR", 20, 120)
    sell(ids, "DEMO-SO-004", "CUS-TAU", "DEMO-CHAIR", 6, 125, paid=True)
    sell(ids, "DEMO-SO-005", "CUS-DELTA", "DEMO-BOLT", 200, 2.5)
    sell(ids, "DEMO-SO-006", "CUS-OMEGA", "DEMO-TABLE", 4, 260, quote=True)

    end = datetime.now(timezone.utc).replace(microsecond=0)
    command("Production Planner", "/api/v1/energy/observations", {
        "carrier": "Electricity", "unit": "kWh", "startAt": (end - timedelta(hours=10)).isoformat(), "endAt": end.isoformat(), "evidenceStatus": "Measured", "quantity": 95,
        "openingReading": None, "closingReading": None, "sourceKey": "DEMO-METER-2", "sourceMetadata": "Synthetic chair line meter", "supersedesId": None,
        "expectedSourceVersion": None, "factorId": None, "allocations": [{"productionOrderId": batch["id"], "warehouseId": None, "legId": None, "quantity": 95, "basis": "Batch meter"}]})

    print("Extended demo data written: 5 products, 3 partners, 5 purchase orders, transfer, 2 recipes, 2 production orders, 4 sales (1 quote), energy.")


def people():
    """Synthetic staff, reviewed time + payroll draft, leave requests and a second posting. Every step skips what already exists."""
    import base64
    from datetime import date, timedelta
    existing = {e["code"]: e for e in get("HR Officer", "/api/v1/employees?pageSize=100")["items"]}
    written = []
    for code, name, dept, title, salary in [("DEMO-OPS-1", "Synthetic Operator Deniz", "Production", "Line operator", 32000),
                                            ("DEMO-OPS-2", "Synthetic Operator Ece", "Production", "Line operator", 31000),
                                            ("DEMO-WH-1", "Synthetic Clerk Mert", "Warehouse", "Stock clerk", 30000),
                                            ("DEMO-SL-1", "Synthetic Rep Selin", "Sales", "Sales representative", 36000)]:
        if code not in existing:
            existing[code] = command("HR Officer", "/api/v1/employees", {"code": code, "userId": None, "name": name, "demoBaseSalary": salary, "leaveAllowance": 14,
                                                                          "department": dept, "title": title, "hireDate": "2025-03-01"})
            written.append(code)
    deniz = existing["DEMO-OPS-1"]

    # The demo payroll policy needs reviewed normal time (or approved leave) on every weekday of the period.
    entries = get("HR Officer", f"/api/v1/time-entries?employeeId={deniz['id']}&from=2026-11-01&to=2026-11-30&pageSize=100")["items"]
    have = {(e["day"], e["kind"]) for e in entries}
    day = date(2026, 11, 1)
    while day.month == 11:
        if day.weekday() < 5 and (day.isoformat(), "Normal") not in have:
            command("HR Officer", "/api/v1/time-entries", {"employeeId": deniz["id"], "day": day.isoformat(), "kind": "Normal", "hours": 8, "overtimeRate": 0, "reviewed": True})
        day += timedelta(days=1)
    for overtime_day in ("2026-11-18", "2026-11-20"):
        if (overtime_day, "Overtime") not in have:
            command("HR Officer", "/api/v1/time-entries", {"employeeId": deniz["id"], "day": overtime_day, "kind": "Overtime", "hours": 3, "overtimeRate": 280, "reviewed": True})
    if not get("HR Officer", f"/api/v1/payroll-drafts?employeeId={deniz['id']}&period=2026-11")["items"]:
        version = next(e for e in get("HR Officer", "/api/v1/employees?pageSize=100")["items"] if e["code"] == "DEMO-OPS-1")["version"]
        command("HR Officer", "/api/v1/payroll-drafts", {"employeeId": deniz["id"], "expectedEmployeeVersion": version, "period": "2026-11", "demoDeductions": 1500})
        written.append("payroll 2026-11")

    def own_leave(role, start, end, approve=False):
        if any(r["startDate"] == start for r in get(role, "/api/v1/me/leave-requests?pageSize=100")["items"]):
            return
        request_row = command(role, "/api/v1/me/leave-requests", {"startDate": start, "endDate": end, "category": "Annual"})
        if approve:
            command("HR Officer", f"/api/v1/leave-requests/{request_row['id']}/decision", {"expectedVersion": request_row["version"], "approve": True, "reason": "Synthetic approval"})
        written.append(f"leave {role} {start}")
    own_leave("Employee", "2026-12-14", "2026-12-16", approve=True)
    own_leave("Employee", "2026-12-28", "2026-12-30")
    own_leave("Manager", "2026-12-21", "2026-12-22")

    if any(p["title"] == "DEMO Production planner" for p in get("HR Officer", "/api/v1/job-postings?pageSize=100")["items"]):
        print("People demo data:", ", ".join(written) if written else "already complete; nothing written.")
        return
    posting = command("HR Officer", "/api/v1/job-postings", {
        "title": "DEMO Production planner", "status": "Open", "minScore": 45,
        "description": "Synthetic posting. Plan furniture production with MRP, balance line capacity and track material shortages in Excel. Lean manufacturing experience is a plus.",
        "keywords": [{"keyword": "MRP", "synonyms": ["material requirements planning"], "weight": 5, "required": True},
                     {"keyword": "Excel", "synonyms": [], "weight": 3, "required": False}, {"keyword": "Lean", "synonyms": ["kaizen"], "weight": 2, "required": False}]})
    for name, file_name, text in [
        ("Demo Candidate Deniz", "deniz.txt", "Synthetic CV. Production planner for five years in a furniture plant. Ran weekly MRP and capacity plans. Kaizen workshops. Advanced Excel."),
        ("Demo Candidate Efe", "efe.txt", "Synthetic CV. Material requirements planning analyst at an electronics assembler. Shortage reports in Excel."),
        ("Demo Candidate Gul", "gul.txt", "Synthetic CV. Graphic designer, brand identity and packaging artwork."),
    ]:
        command("HR Officer", f"/api/v1/job-postings/{posting['id']}/applications",
                {"candidateName": name, "email": None, "fileName": file_name, "contentBase64": base64.b64encode(text.encode()).decode()})
    written.append("posting DEMO Production planner with 3 CVs")
    print("People demo data written:", ", ".join(written))


def main():
    recruitment()
    commerce()
    extended()
    people()


if __name__ == "__main__":
    main()
