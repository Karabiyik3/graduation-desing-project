import { Link } from "react-router-dom";
import { ArrowLeft, Lock } from "lucide-react";
import { Button } from "@/components/ui/button";

function Message({ title, text, icon }: { title: string; text: string; icon?: React.ReactNode }) {
  return (
    <div className="flex flex-col items-center py-20 text-center">
      {icon}
      <h1 className="text-lg font-semibold">{title}</h1>
      <p className="mt-1 text-[13px] text-muted-foreground">{text}</p>
      <Button asChild variant="outline" className="mt-5">
        <Link to="/">
          <ArrowLeft />
          Back to dashboard
        </Link>
      </Button>
    </div>
  );
}

export function NotFoundPage() {
  return <Message title="Page not found" text="The record or page you are looking for does not exist." />;
}

export function ForbiddenPage() {
  return (
    <Message
      title="You do not have access to this screen"
      text="Contact your system administrator if you need access."
      icon={<Lock className="mb-3 size-5 text-muted-foreground" aria-hidden />}
    />
  );
}
