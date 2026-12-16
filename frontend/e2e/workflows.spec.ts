import { expect, test } from "@playwright/test";
import { signIn, switchRole } from "./helpers";

test("sales officer creates an order and sees its remaining quantity", async ({ page }) => {
  await signIn(page, "Sales Officer");
  await page.getByRole("link", { name: "Sales", exact: true }).click();
  await page.getByRole("button", { name: /New/ }).first().click();
  const dialog = page.getByRole("dialog");
  await dialog.getByLabel("Quantity").first().fill("2");
  await dialog.getByRole("button", { name: "Create" }).click();
  await expect(page).toHaveURL(/\/sales\/SAT-/);
  await expect(page.getByRole("columnheader", { name: "To deliver" })).toBeVisible();
});

test("purchase draft goes through approval", async ({ page }) => {
  await signIn(page, "Purchasing Officer");
  await page.getByRole("link", { name: "Purchasing", exact: true }).click();
  await page.getByRole("button", { name: /New/ }).first().click();
  const dialog = page.getByRole("dialog");
  await dialog.getByLabel("Quantity").first().fill("5");
  await dialog.getByLabel("Unit price").first().fill("10");
  await dialog.getByRole("button", { name: "Create" }).click();
  await expect(page).toHaveURL(/\/purchasing\/SAS-/);
  const id = page.url().split("/").pop()!;
  await page.getByRole("button", { name: "Submit for approval" }).click();
  await expect(page.getByText("Pending Approval").first()).toBeVisible();

  await switchRole(page, "General Manager");
  // A reload would reset the in-memory demo data, so navigate inside the app.
  await page.getByRole("link", { name: "Purchasing", exact: true }).click();
  await page.getByRole("row", { name: new RegExp(id) }).click();
  await page.getByRole("button", { name: "Approve" }).click();
  await page.getByRole("dialog").getByRole("button", { name: "Approve" }).click();
  await expect(page.getByText("Approved").first()).toBeVisible();
});

test("order can be cancelled with a reason", async ({ page }) => {
  await signIn(page, "Sales Officer");
  await page.getByRole("link", { name: "Sales", exact: true }).click();
  await page.getByRole("button", { name: /New/ }).first().click();
  await page.getByRole("dialog").getByLabel("Quantity").first().fill("1");
  await page.getByRole("dialog").getByRole("button", { name: "Create" }).click();
  await page.getByRole("button", { name: "Cancel order" }).click();
  await page.getByRole("dialog").getByLabel("Reason").fill("Customer withdrew");
  await page.getByRole("dialog").getByRole("button", { name: "Cancel order" }).click();
  await expect(page.getByText("This order was cancelled: Customer withdrew")).toBeVisible();
});

test("finance reports and partner statement open", async ({ page }) => {
  await signIn(page, "Accountant");
  await page.getByRole("link", { name: "Reports" }).click();
  await expect(page.getByRole("heading", { name: "Financial reports" })).toBeVisible();
  for (const tab of ["Payables ageing", "Cash forecast", "VAT", "Income & balance sheet"]) {
    await page.getByRole("tab", { name: tab }).click();
  }
  await expect(page.getByRole("heading", { name: "Balance sheet" })).toBeVisible();
  await page.getByRole("link", { name: "Invoices" }).click();
  await page.goto("/partners");
  await page.getByRole("row").nth(1).click();
  await expect(page.getByRole("heading", { name: "Account statement" })).toBeVisible();
});

test("warehouse officer posts a stock count difference", async ({ page }) => {
  await signIn(page, "Warehouse Officer");
  await page.getByRole("link", { name: "Stock levels" }).click();
  await page.getByRole("button", { name: "Stock count" }).click();
  const dialog = page.getByRole("dialog");
  const first = dialog.getByRole("spinbutton").first();
  await first.fill("0");
  await dialog.getByRole("button", { name: "Post count" }).click();
  await expect(page.getByText(/Count posted|No differences/)).toBeVisible();
  await page.getByRole("tab", { name: "Movement ledger" }).click();
  await expect(page.getByText(/Stock count/).first()).toBeVisible();
});

test("admin sees the permission matrix and HR the leave calendar", async ({ page }) => {
  await signIn(page, "System Administrator");
  await page.getByRole("link", { name: "Permissions" }).click();
  await expect(page.getByRole("heading", { name: "Role permissions" })).toBeVisible();
  await switchRole(page, "HR Officer");
  await page.getByRole("link", { name: "Human resources" }).click();
  await page.getByRole("tab", { name: "Leave calendar" }).click();
  await expect(page.getByRole("button", { name: "Next month" })).toBeVisible();
});

test("accountant issues a credit note with goods returned", async ({ page }) => {
  await signIn(page, "Accountant");
  await page.getByRole("link", { name: "Invoices" }).click();
  await page.getByRole("row", { name: /FAT-0002/ }).click();
  await page.getByRole("button", { name: "Credit note" }).click();
  const dialog = page.getByRole("dialog");
  await dialog.getByRole("spinbutton").first().fill("1");
  await dialog.getByLabel("Reason").fill("Damaged unit");
  await dialog.getByLabel("Goods returned to").selectOption({ index: 1 });
  await dialog.getByRole("button", { name: "Issue credit note" }).click();
  await expect(page.getByRole("heading", { name: "Credit notes" })).toBeVisible();
  await expect(page.getByText(/ALC-0001/)).toBeVisible();
});
