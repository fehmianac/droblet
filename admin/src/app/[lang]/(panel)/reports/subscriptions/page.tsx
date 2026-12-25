'use client';

import Link from 'next/link';
import { useMemo, useState } from 'react';
import { DateRange, useRange } from '@/components/DateRange';
import { RequirePermission } from '@/components/Shell';
import { BarList, DailyChart } from '@/components/charts';
import { Badge, Button, Card, DataTable, ErrorState, Input, KpiTile, PageHeader, Skeleton, Toggle, useAsync, type Column } from '@/components/ui';
import { api } from '@/lib/api';
import { useI18n } from '@/lib/i18n';
import { downloadText, toCsv } from '@/lib/text';
import type { StoreRevenueBucket, StoreRevenueReport, StoreTransaction } from '@/lib/types';

/** "com.alatech.droplet.premium.monthly" → "premium.monthly": the bundle prefix is the same for every product. */
const shortProduct = (id: string) => id.replace(/^com\.alatech\.droplet\./, '');

function BucketTable({ title, rows, label, money }: { title: string; rows: StoreRevenueBucket[]; label: (k: string) => string; money: (n: number) => string }) {
  const { t, number } = useI18n();
  const s = t.subscriptions;
  return (
    <Card title={title} padded={false}>
      {rows.length === 0 ? (
        <p className="px-5 py-6 text-sm text-muted">{t.common.noResults}</p>
      ) : (
        <table className="w-full text-sm">
          <thead>
            <tr className="border-b border-line bg-stone-50/60 text-left text-xs text-muted">
              <th className="px-5 py-2.5 font-medium">{s.key}</th>
              <th className="px-5 py-2.5 text-right font-medium">{s.charges}</th>
              <th className="px-5 py-2.5 text-right font-medium">{s.refunds}</th>
              <th className="px-5 py-2.5 text-right font-medium">{s.gross}</th>
              <th className="px-5 py-2.5 text-right font-medium">{s.net}</th>
            </tr>
          </thead>
          <tbody>
            {rows.map((r) => (
              <tr key={r.key} className="border-b border-line last:border-b-0">
                <td className="px-5 py-2.5">{label(r.key)}</td>
                <td className="px-5 py-2.5 text-right tabular-nums">{number(r.charges)}</td>
                <td className="px-5 py-2.5 text-right tabular-nums">{number(r.refunds)}</td>
                <td className="px-5 py-2.5 text-right tabular-nums">{money(r.grossMinor)}</td>
                <td className="px-5 py-2.5 text-right font-medium tabular-nums">{money(r.netMinor)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
    </Card>
  );
}

function SubscriptionsInner() {
  const { t, fmt, number, money, date, dateTime, href } = useI18n();
  const s = t.subscriptions;
  const [range, setRange] = useRange(30);
  const [includeTest, setIncludeTest] = useState(false);
  const [query, setQuery] = useState('');
  const report = useAsync(
    () => api.get<StoreRevenueReport>('v1/admin/report/store', { query: { ...range, includeTest } }),
    [range.from, range.to, includeTest],
  );
  const r = report.data;
  const primary = r?.primaryCurrency ?? 'TRY';
  const cur = (n: number) => money(n, primary);
  const total = r?.totals.find((x) => x.currency === primary);
  const others = r?.totals.filter((x) => x.currency !== primary) ?? [];
  const platformName = (k: string) => (s.platforms as Record<string, string>)[k] ?? k;
  const kindOf = (x: StoreTransaction) => (x.kind === 'consumable' ? s.kinds.pack : x.trial ? s.kinds.trial : x.renewal ? s.kinds.renewal : s.kinds.new);

  const rows = useMemo(() => {
    const q = query.trim().toLocaleLowerCase();
    if (!r || !q) return r?.transactions ?? [];
    return r.transactions.filter((x) =>
      [x.tenantName, x.tenantId, x.productId, x.transactionId].some((v) => v?.toLocaleLowerCase().includes(q)),
    );
  }, [r, query]);

  const columns: Column<StoreTransaction>[] = [
    { key: 'paidAt', header: s.date, render: (x) => <span className="whitespace-nowrap">{dateTime(x.paidAt)}</span>, sortValue: (x) => x.paidAt },
    {
      key: 'user',
      header: s.user,
      render: (x) =>
        x.tenantDeleted ? (
          <span className="text-muted">{s.deletedUser}</span>
        ) : (
          <Link href={href(`/users/detail/?id=${encodeURIComponent(x.tenantId)}`)} className="hover:underline">
            {x.tenantName ?? x.tenantId}
          </Link>
        ),
      sortValue: (x) => x.tenantName ?? x.tenantId,
    },
    { key: 'product', header: s.product, render: (x) => <span className="font-mono text-xs">{shortProduct(x.productId)}</span>, sortValue: (x) => x.productId },
    { key: 'type', header: s.type, render: kindOf, sortValue: kindOf },
    { key: 'platform', header: s.platform, render: (x) => platformName(x.platform), sortValue: (x) => x.platform },
    {
      key: 'amount',
      header: s.amount,
      className: 'text-right',
      render: (x) => <span className="tabular-nums">{x.priceMinor === null ? '—' : money(x.priceMinor, x.currency ?? primary)}</span>,
      sortValue: (x) => x.priceMinor ?? -1,
    },
    {
      key: 'status',
      header: s.status,
      render: (x) => (
        <span className="flex flex-wrap gap-1">
          {x.refundedAt ? <Badge tone="red">{s.refundedOn}</Badge> : <Badge tone="green">{s.paid}</Badge>}
          {x.test && <Badge tone="amber">{s.test}</Badge>}
        </span>
      ),
      sortValue: (x) => (x.refundedAt ? 1 : 0),
    },
  ];

  const exportCsv = () => {
    if (!r) return;
    const minor = (n: number | null) => (n === null ? '' : (n / 100).toFixed(2));
    const out: unknown[][] = [['paid_at', 'transaction_id', 'platform', 'product_id', 'type', 'amount', 'currency', 'quantity', 'environment', 'test', 'refunded_at', 'tenant_id']];
    for (const x of r.transactions)
      out.push([x.paidAt, x.transactionId, x.platform, x.productId, x.kind === 'consumable' ? 'pack' : x.trial ? 'trial' : x.renewal ? 'renewal' : 'new',
        minor(x.priceMinor), x.currency ?? '', x.quantity, x.environment ?? '', x.test, x.refundedAt ?? '', x.tenantDeleted ? '' : x.tenantId]);
    downloadText(`droblet-store-${r.from}_${r.to}.csv`, toCsv(out));
  };

  return (
    <div>
      <PageHeader
        title={s.title}
        subtitle={s.subtitle}
        actions={
          <Button variant="secondary" icon="download" disabled={!r} onClick={exportCsv}>
            {t.common.exportCsv}
          </Button>
        }
      />
      <Card className="mb-4">
        <div className="flex flex-wrap items-end justify-between gap-4">
          <DateRange value={range} onChange={setRange} />
          <Toggle checked={includeTest} onChange={setIncludeTest} label={s.includeTest} />
        </div>
        {r && !includeTest && r.hiddenTest > 0 && <p className="mt-3 text-xs text-muted">{fmt(s.hiddenTest, { count: r.hiddenTest })}</p>}
      </Card>
      {report.error ? (
        <Card>
          <ErrorState error={report.error} onRetry={report.reload} />
        </Card>
      ) : !r ? (
        <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
          {Array.from({ length: 4 }, (_, i) => (
            <Skeleton key={i} className="h-[118px] rounded-xl" />
          ))}
        </div>
      ) : (
        <div className="space-y-4">
          <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
            <KpiTile
              icon="users"
              tone="blue"
              label={s.activeSubscribers}
              value={number(r.subscribers.active)}
              sub={r.subscribers.gracePeriod || r.subscribers.billingRetry ? fmt(s.activeSub, { grace: r.subscribers.gracePeriod, retry: r.subscribers.billingRetry }) : undefined}
            />
            <KpiTile
              icon="trending"
              label={s.gross}
              value={cur(total?.grossMinor ?? 0)}
              sub={`${s.charges} ${number(r.charges)} · ${s.refunded} ${cur(total?.refundedMinor ?? 0)}`}
            />
            <KpiTile icon="check" tone="green" label={s.net} value={cur(total?.netMinor ?? 0)} />
            <KpiTile
              icon="gift"
              tone="amber"
              label={s.newSubscriptions}
              value={number(r.newSubscriptions)}
              sub={`${s.renewals} ${number(r.renewals)} · ${s.trials} ${number(r.trials)} · ${s.packs} ${number(r.packs)} · ${s.refunds} ${number(r.refunds)}`}
            />
          </div>
          {(others.length > 0 || r.unpriced > 0) && (
            <Card>
              {others.length > 0 && (
                <p className="text-sm">
                  <span className="font-medium">{s.otherCurrencies}: </span>
                  {others.map((o) => `${money(o.netMinor, o.currency)} (${number(o.charges)} ${s.charges.toLocaleLowerCase()})`).join(' · ')}
                </p>
              )}
              {r.unpriced > 0 && <p className="mt-1 text-xs text-muted">{fmt(s.unpriced, { count: r.unpriced })}</p>}
            </Card>
          )}
          <Card title={s.byDay}>
            <DailyChart
              days={r.byDay.map((d) => ({ day: d.day, bar: d.newSubscriptions + d.renewals + d.packs, line: d.netMinor / 100 }))}
              label={s.byDay}
              barLabel={s.charges}
              lineLabel={`${s.net} (${primary})`}
            />
          </Card>
          <div className="grid gap-4 xl:grid-cols-2">
            <Card title={s.subscribersByProduct}>
              {r.subscribers.byProduct.length === 0 ? (
                <p className="text-sm text-muted">{t.common.noResults}</p>
              ) : (
                <BarList items={r.subscribers.byProduct.map((b) => ({ label: shortProduct(b.key), value: b.active }))} format={number} />
              )}
            </Card>
            <Card title={s.subscribersByPlatform}>
              {r.subscribers.byPlatform.length === 0 ? (
                <p className="text-sm text-muted">{t.common.noResults}</p>
              ) : (
                <BarList items={r.subscribers.byPlatform.map((b) => ({ label: platformName(b.key), value: b.active }))} format={number} />
              )}
            </Card>
            <BucketTable title={s.byProduct} rows={r.byProduct} label={shortProduct} money={cur} />
            <BucketTable title={s.byPlatform} rows={r.byPlatform} label={platformName} money={cur} />
          </div>
          <Card title={s.transactions} padded={false}>
            <div className="border-b border-line px-5 py-3">
              <Input value={query} onChange={(e) => setQuery(e.target.value)} placeholder={s.searchPlaceholder} aria-label={s.searchPlaceholder} className="max-w-sm" />
            </div>
            <DataTable columns={columns} rows={rows} rowKey={(x) => `${x.platform}:${x.transactionId}`} />
            {r.transactionsTruncated && <p className="px-5 py-3 text-xs text-muted">{s.truncated}</p>}
          </Card>
          <Card title={s.byDay} padded={false}>
            <div className="max-h-96 overflow-y-auto">
              <table className="w-full text-sm">
                <thead className="sticky top-0 bg-stone-50">
                  <tr className="border-b border-line text-left text-xs text-muted">
                    <th className="px-5 py-2.5 font-medium">{s.day}</th>
                    <th className="px-5 py-2.5 text-right font-medium">{s.newSubscriptions}</th>
                    <th className="px-5 py-2.5 text-right font-medium">{s.renewals}</th>
                    <th className="px-5 py-2.5 text-right font-medium">{s.packs}</th>
                    <th className="px-5 py-2.5 text-right font-medium">{s.refunds}</th>
                    <th className="px-5 py-2.5 text-right font-medium">{s.gross}</th>
                    <th className="px-5 py-2.5 text-right font-medium">{s.net}</th>
                  </tr>
                </thead>
                <tbody>
                  {[...r.byDay].reverse().map((d) => (
                    <tr key={d.day} className="border-b border-line last:border-b-0">
                      <td className="px-5 py-2 whitespace-nowrap">{date(d.day)}</td>
                      <td className="px-5 py-2 text-right tabular-nums">{d.newSubscriptions}</td>
                      <td className="px-5 py-2 text-right tabular-nums">{d.renewals}</td>
                      <td className="px-5 py-2 text-right tabular-nums">{d.packs}</td>
                      <td className="px-5 py-2 text-right tabular-nums">{d.refunds}</td>
                      <td className="px-5 py-2 text-right tabular-nums">{cur(d.grossMinor)}</td>
                      <td className="px-5 py-2 text-right tabular-nums">{cur(d.netMinor)}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </Card>
        </div>
      )}
    </div>
  );
}

export default function SubscriptionsPage() {
  return (
    <RequirePermission permission="analytics.view">
      <SubscriptionsInner />
    </RequirePermission>
  );
}
