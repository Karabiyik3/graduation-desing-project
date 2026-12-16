import { expect, test } from "@playwright/test";
import { signIn, switchRole } from "./helpers";

test("a purchase request becomes a draft purchase order", async ({ page }) => {
  await signIn(page, "Production Planner");
  await page.getByRole("link", { name: "Purchase requests" }).click();
  await page.getByRole("button", { name: "New request" }).click();
  const dialog = page.getByRole("dialog");
  await dialog.getByLabel("Quantity").fill("3");
  await dialog.getByLabel("Reason").fill("Line running low");
  await dialog.getByRole("button", { name: "Save" }).click();
  await expect(page.getByRole("cell", { name: "Line running low" })).toBeVisible();

  await switchRole(page, "Purchasing Officer");
  await page.getByRole("link", { name: "Purchase requests" }).click();
  await page.getByRole("checkbox", { name: /^Select TLP-/ }).check();
  await page.getByRole("button", { name: /Create draft order/ }).click();
  const order = page.getByRole("dialog");
  await order.getByPlaceholder("Unit price ₺").first().fill("12");
  await order.getByRole("button", { name: "Create draft" }).click();
  await expect(page).toHaveURL(/\/purchasing\/SAS-/);
  await expect(page.getByText(/From requests TLP-/)).toBeVisible();
});

test("accountant sets a monthly budget", async ({ page }) => {
  await signIn(page, "Accountant");
  await page.getByRole("link", { name: "Reports" }).click();
  await page.getByRole("tab", { name: "Budget vs actual" }).click();
  await page.getByLabel("Add account").selectOption({ index: 1 });
  await page.getByRole("button", { name: "Add", exact: true }).click();
  const input = page.getByRole("spinbutton", { name: /^Budget / }).first();
  await input.fill("1500");
  await page.getByRole("button", { name: "Save", exact: true }).first().click();
  await expect(page.getByText("Budget saved.")).toBeVisible();
});

test("planner sees work center load and inspects a finished batch", async ({ page }) => {
  await signIn(page, "Production Planner");
  await page.getByRole("link", { name: "Production", exact: true }).click();
  await page.getByRole("tab", { name: "Work centers" }).click();
  await expect(page.getByRole("cell", { name: "Assembly line" })).toBeVisible();
  await page.getByRole("tab", { name: "Orders" }).click();
  await page.getByRole("row", { name: /Completed/ }).first().click();
  await page.getByLabel("Inspection note").fill("Visual check");
  await page.getByRole("button", { name: "Record" }).click();
  await expect(page.getByText("Inspection recorded.")).toBeVisible();
});

test("the interface switches to Turkish", async ({ page }) => {
  await signIn(page, "Accountant");
  await page.getByRole("button", { name: "Türkçeye geç" }).click();
  await expect(page.getByRole("link", { name: "Faturalar" })).toBeVisible();
  await page.getByRole("button", { name: "Switch to English" }).click();
  await expect(page.getByRole("link", { name: "Invoices" })).toBeVisible();
});
