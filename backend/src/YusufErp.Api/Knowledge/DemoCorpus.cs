namespace YusufErp.Api.Knowledge;

public sealed record DemoDocument(string FileName, string Title, string Version, string[] Roles, string Text);

/// <summary>Synthetic policy corpus for the local demo (SC07, SC10, SC11). Not real company policy.</summary>
public static class DemoCorpus
{
    public static readonly IReadOnlyList<DemoDocument> Documents =
    [
        new("procurement-policy-v1.0.txt", "Procurement Policy", "1.0", ["Administrator", "Manager", "Purchasing Officer", "Accountant", "Warehouse Officer"], """
            Procurement Policy
            Version 1.0 - Synthetic document for the AI Assisted ERP academic prototype. Not a real company policy.

            1. Purpose and Scope

            This policy defines how the organization requests, approves, orders and receives purchased materials. It applies to every purchase order created in the ERP system, whether it is entered manually through the purchasing forms or prepared through the AI assistant.

            2. Roles and Responsibilities

            The Purchasing Officer prepares purchase order drafts, selects suppliers according to Section 4 and submits complete drafts for approval. The Manager reviews submitted purchase orders and approves or rejects them with a reason. The Warehouse Officer records goods receipts only against approved purchase orders. The Accountant records supplier invoices and payments and checks that each invoice is linked to an approved order and a goods receipt.

            3. Approval of Purchase Orders

            Every purchase order starts in Draft status. A Draft has no business effect: it does not reserve budget, it is not sent to the supplier and it does not create a stock movement.

            A Draft must be submitted by a user with purchasing permission and approved by a Manager before it can be sent to the supplier. This rule also applies to drafts prepared by the AI assistant. Confirming an AI proposal only creates the Draft; it never completes the business approval.

            The approving Manager must not be the same person who submitted the order. If the order lines, quantities or prices change after submission, the order returns to Draft and must be submitted again.

            Rejected purchase orders keep their history. The rejection reason is recorded and the order cannot be received.

            4. Supplier Selection

            Purchases above TRY 10,000 including tax require at least two documented supplier quotations unless the supplier is the only qualified source. The preferred supplier for panel materials is Nova Materials. A different supplier may be selected when the preferred supplier cannot deliver within the required production date.

            Supplier master data, including payment terms and contact details, is maintained only by authorized purchasing users.

            5. Receiving and Invoice Matching

            Goods may be received only against an approved purchase order and only up to the ordered quantity. Over-receipts are refused and must be handled through a new or amended order.

            Before a supplier invoice is paid, the Accountant performs a three-way match between the approved purchase order, the goods receipt and the supplier invoice. Differences above 2 percent of the line amount must be investigated before payment.

            6. Urgent Purchases

            An urgent purchase still requires Manager approval. The Manager may approve an urgent order on the same day, but the approval must be recorded in the system before the supplier is contacted.
            """),
        new("inventory-procedure-v1.0.txt", "Inventory and Warehouse Procedure", "1.0", ["Administrator", "Manager", "Warehouse Officer", "Production Planner", "Purchasing Officer", "Sales Officer"], """
            Inventory and Warehouse Procedure
            Version 1.0 - Synthetic document for the AI Assisted ERP academic prototype. Not a real company procedure.

            1. Purpose

            This procedure describes how stock is recorded, moved, counted and replenished across the organization's warehouses so that every quantity can be traced to its source document.

            2. Stock Movements

            Every change in stock is recorded as a stock movement linked to its source: a goods receipt, a sales delivery, a production order or an approved manual adjustment. Posted movements are never edited or deleted. A wrong movement is corrected with a linked reversal movement followed by a new correct movement.

            The system refuses any movement that would make the available quantity of a product in a warehouse negative.

            3. Transfers Between Warehouses

            A transfer moves quantity and value from one warehouse to another in a single movement. A transfer must specify both the source and the destination warehouse. Incomplete transfers are refused. The Warehouse Officer of the receiving site confirms the arrival.

            4. Reorder Levels and Replenishment

            Each product has a reorder level. When the available quantity in a warehouse falls below the reorder level, the product appears in the replenishment list. The Purchasing Officer reviews this list at least once per working day and prepares purchase order drafts for the missing quantities.

            For production materials, the Production Planner compares planned production requirements with available stock before releasing a production order. A shortage must be reported to purchasing before the production start date.

            5. Inventory Valuation

            Stock is valued with the weighted average cost method per product and warehouse. Receipts update the average cost. Issues and deliveries use the current average cost at the time of posting.

            6. Cycle Counting

            Each warehouse counts its high-value products every month and all other products every quarter. Count differences are recorded as manual adjustment movements with a reason and must be approved by a Manager when the value difference exceeds TRY 1,000.
            """),
        new("leave-policy-v1.0.txt", "Leave Policy", "1.0", ["Administrator", "Manager", "Sales Officer", "Purchasing Officer", "Warehouse Officer", "Accountant", "Production Planner", "HR Officer", "Employee"], """
            Leave Policy
            Version 1.0 - Synthetic document for the AI Assisted ERP academic prototype. Not a real company policy and not legal advice.

            1. Scope

            This policy applies to all employees who have a linked employee record in the ERP system. It describes annual leave, requests and approval.

            2. Annual Leave Allowance

            Each employee receives an annual leave allowance of 20 working days per calendar year. Employees with more than five years of service receive 24 working days. Weekends and public holidays are not counted as leave days.

            Unused leave of up to 5 days may be carried over to the first quarter of the next year. Carried-over days that are not used by 31 March expire.

            3. Requesting Leave

            Employees request leave through the self-service leave form or through the AI assistant. The AI assistant can only prepare a request for the employee who is signed in; it cannot request leave for another person. A request prepared by the assistant is created only after the employee reviews and confirms it.

            A new request is created with Pending status. Requests must be submitted at least 5 working days before the first day of leave, except for urgent personal reasons.

            4. Approval

            The HR Officer approves or rejects each pending request. The remaining allowance is reduced only when a request is approved, not when it is submitted. Requests that overlap with an existing pending or approved request are refused. A rejected request records the reason.

            5. Cancellation

            An employee may cancel a pending request at any time. Cancelling an approved request requires HR Officer approval and restores the allowance.
            """),
        new("compensation-guideline-v1.0.txt", "Compensation and Overtime Guideline", "1.0", ["HR Officer"], """
            Compensation and Overtime Guideline
            Version 1.0 - Synthetic, restricted HR document for the AI Assisted ERP academic prototype. Contains illustrative values only.

            1. Confidentiality

            This guideline is restricted to HR Officers. Individual salaries, pay bands and payroll drafts must not be disclosed to other employees.

            2. Pay Bands

            Illustrative monthly base pay bands are: Band A from TRY 30,000 to TRY 40,000; Band B from TRY 40,001 to TRY 55,000; Band C from TRY 55,001 to TRY 75,000. Each employee record stores one demo base salary within the assigned band.

            3. Overtime

            Overtime must be recorded as reviewed time entries. Weekday overtime is paid at 1.5 times the hourly base rate. Weekend and public holiday overtime is paid at 2 times the hourly base rate. The hourly base rate is the monthly base salary divided by 225.

            4. Payroll Drafts

            Payroll drafts in the ERP prototype are illustrative calculations only. They combine base pay, reviewed overtime and configured demo deductions. They do not create bank payments or statutory filings.
            """),
    ];
}
