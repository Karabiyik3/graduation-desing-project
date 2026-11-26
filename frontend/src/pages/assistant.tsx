import { Bot, FileText, SendHorizontal, ShieldCheck } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card, CardHeader } from "@/components/ui/card";
import { Input } from "@/components/ui/input";
import { Badge, PageHeader } from "@/components/ui/kit";

const READ_TOOLS = ["Stock status", "Material requirements", "Permitted financial summary", "Personal leave information", "Energy indicators"];
const WRITE_ACTIONS = ["Creating a purchase draft", "Creating your own leave request"];

/** S09 hazır olana kadar yanıt üretmez; sahte AI sonucu gösterilmez. */
export function AssistantPage() {
  return (
    <>
      <PageHeader title="AI Assistant" description="Answers based on documents and permitted ERP data." actions={<Badge tone="warn">Live site only</Badge>} />
      <div className="grid gap-4 lg:grid-cols-[minmax(0,1fr)_300px]">
        <Card className="flex min-h-[420px] flex-col">
          <div className="flex flex-1 flex-col items-center justify-center p-6 text-center">
            <Bot className="mb-3 size-6 text-muted-foreground" aria-hidden />
            <p className="text-sm font-medium">The assistant is not available in demo mode</p>
            <p className="mt-1 max-w-sm text-[13px] text-muted-foreground">
              Sign in to the live site to use the Knowledge and AI assistant. Demo mode never produces sample answers.
            </p>
          </div>
          <form className="flex gap-2 border-t p-3" onSubmit={(e) => e.preventDefault()}>
            <Input aria-label="Question" disabled placeholder="Available on the live site" />
            <Button type="submit" size="icon" disabled aria-label="Send"><SendHorizontal /></Button>
          </form>
        </Card>
        <div className="space-y-4">
          <Card>
            <CardHeader title={<span className="flex items-center gap-1.5"><FileText className="size-4" aria-hidden />Data it can read</span>} description="Your current permissions are checked on every call." />
            <ul className="space-y-1.5 p-4 text-[13px]">{READ_TOOLS.map((item) => <li key={item}>{item}</li>)}</ul>
          </Card>
          <Card>
            <CardHeader title={<span className="flex items-center gap-1.5"><ShieldCheck className="size-4" aria-hidden />Actions it can propose</span>} description="Nothing is recorded without your confirmation." />
            <ul className="space-y-1.5 p-4 text-[13px]">{WRITE_ACTIONS.map((item) => <li key={item}>{item}</li>)}</ul>
          </Card>
        </div>
      </div>
    </>
  );
}
