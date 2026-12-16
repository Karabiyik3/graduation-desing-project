import { Fragment, useCallback, useEffect, useState, type ReactNode } from "react";
import { Loader2, Sparkles } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Badge, ErrorNote, toast } from "@/components/ui/kit";
import { api } from "@/lib/api";

/* B20c (live mode, HR Officer): AI similarity column, keyword suggestions and candidate summaries. None of them changes the rule
   score or decides; HR applies suggestions through the normal posting edit and makes every decision. */

interface KeywordRule { keyword: string; synonyms: string[]; weight: number; required: boolean }
interface PostingLike { id: string; title: string; description: string; status: string; minScore: number; keywords: KeywordRule[]; version: number }
interface AiMatch { applicationId: string; similarity: number | null; modelId: string | null; computedAt: string | null }
interface Suggestion extends KeywordRule { reason: string }
interface CvSentence { label: string; text: string }
interface Summary { text: string; grounded: boolean; citedSentences: CvSentence[]; modelId: string }

const errorText = (error: unknown) => (error instanceof Error ? error.message : "The action could not be completed.");

/** Latest AI similarity per application, plus a runner that recomputes it for every readable CV. */
export function useAiMatch(postingId: string | undefined) {
  const [scores, setScores] = useState<Map<string, AiMatch>>(new Map());
  const [busy, setBusy] = useState(false);
  const apply = (rows: AiMatch[]) => setScores(new Map(rows.map((r) => [r.applicationId, r])));
  const reload = useCallback(() => {
    if (postingId) api.get<AiMatch[]>(`/v1/job-postings/${postingId}/ai-match`).then(apply, () => undefined);
  }, [postingId]);
  useEffect(reload, [reload]);
  const run = async () => {
    if (!postingId) return;
    setBusy(true);
    try {
      apply(await api.post<AiMatch[]>(`/v1/job-postings/${postingId}/ai-match`));
      toast("AI similarity updated. The rule score is unchanged.");
    } catch (error) {
      toast(errorText(error), "error");
    } finally {
      setBusy(false);
    }
  };
  return { scores, busy, run, reload };
}

export function SimilarityCell({ match }: { match: AiMatch | undefined }) {
  if (!match || match.similarity === null) return <>—</>;
  return <span title={`AI suggestion from ${match.modelId}; does not change the score`}><Badge tone="info">{match.similarity}</Badge></span>;
}

/** Suggestions are not saved: HR ticks the ones to keep and they are added with the normal posting update. */
export function KeywordSuggestions({ posting, onApplied }: { posting: PostingLike; onApplied: () => void }) {
  const [state, setState] = useState<{ busy: boolean; items?: Suggestion[]; dropped?: string[]; picked: Set<string> }>({ busy: false, picked: new Set() });
  const suggest = async () => {
    setState({ busy: true, picked: new Set() });
    try {
      const result = await api.post<{ suggestions: Suggestion[]; dropped: string[] }>(`/v1/job-postings/${posting.id}/keyword-suggestions`);
      setState({ busy: false, items: result.suggestions, dropped: result.dropped, picked: new Set(result.suggestions.map((s) => s.keyword)) });
    } catch (error) {
      setState({ busy: false, picked: new Set() });
      toast(errorText(error), "error");
    }
  };
  const apply = async () => {
    const chosen = (state.items ?? []).filter((s) => state.picked.has(s.keyword)).map(({ keyword, synonyms, weight, required }) => ({ keyword, synonyms, weight, required }));
    try {
      await api.post(`/v1/job-postings/${posting.id}`, {
        requestId: crypto.randomUUID(),
        data: { id: posting.id, expectedVersion: posting.version, title: posting.title, description: posting.description, status: posting.status, minScore: posting.minScore,
          keywords: [...posting.keywords, ...chosen] },
      });
      toast(`${chosen.length} keyword${chosen.length === 1 ? "" : "s"} added. CVs are rescreened with the updated rules.`);
      setState({ busy: false, picked: new Set() });
      onApplied();
    } catch (error) {
      toast(errorText(error), "error");
    }
  };
  const toggle = (keyword: string) => setState((s) => {
    const picked = new Set(s.picked);
    if (picked.has(keyword)) picked.delete(keyword); else picked.add(keyword);
    return { ...s, picked };
  });

  return (
    <div className="space-y-2 border-t p-4">
      <Button size="sm" variant="ghost" disabled={state.busy} onClick={() => void suggest()}>
        {state.busy ? <Loader2 className="animate-spin" /> : <Sparkles />}Suggest keywords with AI
      </Button>
      {state.items && (
        <div className="space-y-2 text-[13px]">
          {state.items.length === 0 && <p className="text-muted-foreground">No new keyword found in the posting text.</p>}
          <ul className="space-y-1.5">
            {state.items.map((s) => (
              <li key={s.keyword}>
                <label className="flex items-start gap-2">
                  <input type="checkbox" className="mt-0.5" checked={state.picked.has(s.keyword)} onChange={() => toggle(s.keyword)} />
                  <span>
                    <span className="font-medium">{s.keyword}</span> <span className="text-xs text-muted-foreground">×{s.weight}</span>
                    {s.required && <> <Badge tone="warn">required</Badge></>}
                    {s.synonyms.length > 0 && <span className="text-xs text-muted-foreground"> · {s.synonyms.join(", ")}</span>}
                    {s.reason && <span className="block text-xs text-muted-foreground">“{s.reason}”</span>}
                  </span>
                </label>
              </li>
            ))}
          </ul>
          {(state.dropped?.length ?? 0) > 0 && <p className="text-xs text-warn">Not suggested (protected characteristic): {state.dropped!.join(", ")}</p>}
          {state.items.length > 0 && <Button size="sm" disabled={state.picked.size === 0} onClick={() => void apply()}>Add {state.picked.size} to the posting</Button>}
        </div>
      )}
    </div>
  );
}

function SummaryText({ text, sentences }: { text: string; sentences: CvSentence[] }) {
  const known = new Map(sentences.map((s) => [s.label.toUpperCase(), s]));
  const parts: ReactNode[] = [];
  let last = 0;
  for (const match of text.matchAll(/\[([^[\]]{1,60})\]/g)) {
    const labels = [...match[1].matchAll(/\b(S\d{1,3})\b/gi)].map((m) => m[1].toUpperCase());
    if (!labels.length) continue;
    parts.push(text.slice(last, match.index));
    parts.push(
      <span key={match.index} className="whitespace-nowrap">
        {labels.map((label) => (
          <span key={label} title={known.get(label)?.text ?? "Unverified sentence"}
            className={known.has(label) ? "mx-0.5 rounded bg-info-soft px-1 text-[11px] font-medium text-info" : "mx-0.5 rounded bg-muted px-1 text-[11px] text-muted-foreground"}>
            {label}{known.has(label) ? "" : "?"}
          </span>
        ))}
      </span>,
    );
    last = (match.index ?? 0) + match[0].length;
  }
  parts.push(text.slice(last));
  return <p className="whitespace-pre-wrap text-[13px] leading-relaxed">{parts.map((p, i) => <Fragment key={i}>{p}</Fragment>)}</p>;
}

/** Candidate vs posting comparison citing CV sentences; it gives no score and no hire/reject advice. */
export function CandidateAiSummary({ applicationId, readable }: { applicationId: string; readable: boolean }) {
  const [state, setState] = useState<{ busy: boolean; result?: Summary; error?: string }>({ busy: false });
  if (!readable) return null;
  const run = async () => {
    setState({ busy: true });
    try {
      setState({ busy: false, result: await api.post<Summary>(`/v1/applications/${applicationId}/ai-summary`, { language: navigator.language }) });
    } catch (error) {
      setState({ busy: false, error: errorText(error) });
    }
  };
  return (
    <div className="mb-3 space-y-2">
      <Button size="sm" variant="ghost" disabled={state.busy} onClick={() => void run()}>
        {state.busy ? <Loader2 className="animate-spin" /> : <Sparkles />}AI comparison with the posting
      </Button>
      {state.error && <ErrorNote>{state.error}</ErrorNote>}
      {state.result && (
        <div className="space-y-2 rounded-md border-l-2 border-info bg-info-soft/40 px-3 py-2">
          <div className="flex flex-wrap items-center gap-2">
            {state.result.grounded ? <Badge tone="ok">Cites the CV</Badge> : <Badge tone="warn">No CV sentence cited</Badge>}
            <span className="text-[11.5px] text-muted-foreground">{state.result.modelId}</span>
          </div>
          <SummaryText text={state.result.text} sentences={state.result.citedSentences} />
          {state.result.citedSentences.length > 0 && (
            <ul className="space-y-0.5 text-[12px] text-muted-foreground">
              {state.result.citedSentences.map((s) => <li key={s.label}><span className="font-medium">[{s.label}]</span> {s.text}</li>)}
            </ul>
          )}
          <p className="text-[11.5px] text-muted-foreground">AI summary only. It does not score, rank or decide; HR makes every decision.</p>
        </div>
      )}
    </div>
  );
}
