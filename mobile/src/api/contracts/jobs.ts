/**
 * Long-running AI jobs as the app sees them. On the wire (`GET v1/tenant/job/{id}`, `JobWire` in
 * `../wire/core`) the status is `queued | processing | completed | failed` and a failed job carries a
 * `failure` enum; `toJob` maps both. A start request (202) answers the wire job (or `{ status, job }`);
 * the hooks reduce it to `JobAccepted`.
 */
export type JobKind = 'stylist-outfit' | 'stylist-week' | 'stylist-complete' | 'tryon' | 'item-process' | 'trip-pack' | 'palette';

export type JobStatus = 'queued' | 'running' | 'done' | 'failed';

/** What a start hook resolves with: the id to poll. Starts are idempotent on the request's `requestId`. */
export type JobAccepted = { jobId: string };

export type JobError = {
  /** App code from the wire `failure`: `generation_failed`, `generation_timeout`, `guard_rejected`, `source_deleted`, `no_face_detected`. */
  code: string;
  /** True when the reserved credit was given back (the UI says so). */
  creditRefunded: boolean;
  /** `photo_unsuitable` only: what was wrong with which photo (the server deleted it). */
  photo?: { issue: 'notFullBody' | 'tooDark' | 'multiplePeople' | 'blurry' | 'noFace'; kind: 'body' | 'face' } | null;
  /** `guard_rejected` of an outfit-photo try-on: why the chosen outfit photo cannot be used (no credit was used). */
  reference?: 'noPerson' | 'multiplePeople' | 'noClothing' | 'minor' | null;
  /** `source_deleted` of a try-on because a piece's image could not be read (not a deleted photo): the pieces, ids only. */
  garmentUnavailable?: string[];
};

/** GET v1/tenant/job/{id} */
export type Job<TResult> = {
  id: string;
  kind: JobKind;
  status: JobStatus;
  /** Always null from the API (drafts carry their own `total` / `processed`); fixtures may set it. */
  progress: { done: number; total: number } | null;
  /** Present when `status === 'done'`. */
  result: TResult | null;
  /** Present when `status === 'failed'`. */
  error: JobError | null;
  /** While running: when the server suggests polling next (ms, from recent jobs of this kind); absent otherwise. */
  retryAfterMs?: number | null;
};
