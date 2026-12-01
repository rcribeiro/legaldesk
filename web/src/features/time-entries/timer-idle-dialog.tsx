import { Button } from "@/components/ui/button";
import { Dialog } from "@/components/ui/dialog";
import { useI18n } from "@/i18n/i18n";

import type { Timer } from "./timer-api";
import { timerMessages } from "./timer-panel-messages";

/** Idle Time (glossary): the User came back to a running Timer after a while away; keep, discard or move that time. */
export function IdleDialog({
  timer,
  idleFrom,
  onAnswer,
}: {
  timer: Timer;
  idleFrom: string;
  onAnswer: (answer: "keep" | "discard" | "split") => void;
}) {
  const { m, format, date } = useI18n(timerMessages);
  const time = new Date(idleFrom).toLocaleTimeString([], { hour: "2-digit", minute: "2-digit" });
  const name = timer.title ?? timer.narrative?.slice(0, 40) ?? format(m.untitled, { date: date(timer.workedOn) });
  return (
    <Dialog
      open
      onOpenChange={(open) => !open && onAnswer("keep")}
      title={m.idleTitle}
      description={format(m.idleBody, { name, time })}
      closeLabel={m.keep}
      tour="idle-dialog"
      footer={
        <>
          <Button variant="ghost" onClick={() => onAnswer("keep")}>
            {m.keep}
          </Button>
          <Button variant="outline" onClick={() => onAnswer("split")}>
            {m.split}
          </Button>
          <Button onClick={() => onAnswer("discard")}>{m.discard}</Button>
        </>
      }
    />
  );
}
