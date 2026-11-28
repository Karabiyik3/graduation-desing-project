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
        account = ACCOUNTS[role]
        TOKENS[role] = request("POST", "/api/development/token", None, {"email": account["Email"], "password": account["Password"]})["accessToken"]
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


def main():
    recruitment()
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


if __name__ == "__main__":
    main()
