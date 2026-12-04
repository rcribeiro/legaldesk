/**
 * One queue of writes per row (docs/specs/prebill-review-ux-v2.md §4.2): a commit made while the row's previous one is in flight runs
 * after it, whatever that one's outcome, so fast Tab-typing never reorders the writes of a row, and each job reads the row's version
 * when it starts (the one the previous answer brought). Rows don't wait for each other.
 */
export class RowQueue {
  private readonly tails = new Map<string, Promise<unknown>>();

  run<T>(row: string, job: () => Promise<T>): Promise<T> {
    const previous = this.tails.get(row) ?? Promise.resolve();
    const next = previous.then(job, job);
    const tail = next.then(
      () => undefined,
      () => undefined,
    );
    this.tails.set(row, tail);
    void tail.then(() => {
      if (this.tails.get(row) === tail) this.tails.delete(row);
    });
    return next;
  }

  /** Whether the row has a write in flight or waiting. */
  busy(row: string): boolean {
    return this.tails.has(row);
  }
}
