'use client';

import Link from 'next/link';
import { useCallback, useEffect, useState, type FormEvent } from 'react';
import { callApi, problemText } from '@/client/api';
import { ReportButton } from '@/components/community/ReportButton';
import { Alert } from '@/components/ui/Alert';
import { Button } from '@/components/ui/Button';
import { confidenceKey } from '@/client/rankings';
import { TextField } from '@/components/ui/TextField';
import { useI18n } from '@/i18n/client';
import type { MessageKey } from '@/i18n/translate';

type Summary = { ratingCount: number; average: number | null; enoughRatings: boolean; score?: number | null; confidence?: string };
type PublicReview = { id: string; nickname: string; stars: number | null; text: string; chips: string[]; createdAt: string };
type ReviewPage = { items: PublicReview[]; page: number; pageSize: number; total: number };
type MyReview = { text: string; chips: string[]; status: string; reason: string | null };

const CHIPS: Record<string, string[]> = {
  longevity: ['short', 'moderate', 'long'],
  projection: ['soft', 'moderate', 'strong'],
  season: ['spring', 'summer', 'autumn', 'winter'],
  occasion: ['daily', 'work', 'evening', 'special'],
};

function chipLabel(chip: string, t: (k: MessageKey) => string): string {
  const [group, value] = chip.split(':');
  return `${t(`community.chip.${group}` as MessageKey)}: ${t(`community.chip.${group}.${value}` as MessageKey)}`;
}

// Ratings, reviews and the write form of one fragrance page. Everything user-written is rendered as text, never as HTML.
export function CommunitySection({ fragranceId }: { fragranceId: string }) {
  const { t, locale } = useI18n();
  const base = `/api/v1/fragrances/${encodeURIComponent(fragranceId)}`;
  const [summary, setSummary] = useState<Summary | null>(null);
  const [reviews, setReviews] = useState<ReviewPage | null>(null);
  const [signedIn, setSignedIn] = useState<boolean | null>(null);
  const [myStars, setMyStars] = useState<number | null>(null);
  const [nickname, setNickname] = useState<string | null>(null);
  const [mine, setMine] = useState<MyReview | null>(null);
  const [message, setMessage] = useState<{ kind: 'error' | 'success'; text: string } | null>(null);
  const [text, setText] = useState('');
  const [chips, setChips] = useState<Record<string, string>>({});
  const [nick, setNick] = useState('');

  const load = useCallback(async () => {
    const [s, r, my, nn, rv] = await Promise.all([
      callApi('GET', `${base}/community`),
      callApi('GET', `${base}/reviews?page=1`),
      callApi('GET', `/api/v1/me/fragrances/${encodeURIComponent(fragranceId)}/rating`),
      callApi('GET', '/api/v1/me/nickname'),
      callApi('GET', `/api/v1/me/fragrances/${encodeURIComponent(fragranceId)}/review`),
    ]);
    if (s.ok) setSummary(s.data as Summary);
    if (r.ok) setReviews(r.data as ReviewPage);
    setSignedIn(my.status !== 401);
    if (my.ok) setMyStars((my.data as { stars: number | null }).stars);
    if (nn.ok) setNickname((nn.data as { nickname: string | null }).nickname);
    if (rv.ok) {
      const review = (rv.data as { review: MyReview | null }).review;
      setMine(review);
      if (review) {
        setText(review.text);
        setChips(Object.fromEntries(review.chips.map((c) => c.split(':') as [string, string])));
      }
    }
  }, [base, fragranceId]);

  useEffect(() => {
    // Initial load of the public data and of the signed-in user's own state.
    // eslint-disable-next-line react-hooks/set-state-in-effect
    void load();
  }, [load]);

  async function rate(stars: number) {
    setMessage(null);
    const r = await callApi('PUT', `${base}/rating`, { stars });
    if (!r.ok) return setMessage({ kind: 'error', text: problemText(r, t) });
    setMyStars(stars);
    setSummary(r.data as Summary);
  }

  async function unrate() {
    await callApi('DELETE', `${base}/rating`);
    setMyStars(null);
    void load();
  }

  async function saveNickname(e: FormEvent) {
    e.preventDefault();
    const r = await callApi('PUT', '/api/v1/me/nickname', { nickname: nick });
    if (!r.ok) return setMessage({ kind: 'error', text: problemText(r, t) });
    setNickname((r.data as { nickname: string }).nickname);
    setMessage(null);
  }

  async function saveReview(e: FormEvent) {
    e.preventDefault();
    setMessage(null);
    const r = await callApi('PUT', `${base}/review`, { text, chips: Object.entries(chips).filter(([, v]) => v).map(([g, v]) => `${g}:${v}`) });
    if (!r.ok) return setMessage({ kind: 'error', text: problemText(r, t) });
    const review = (r.data as { review: MyReview }).review;
    setMine(review);
    setMessage({ kind: 'success', text: review.status === 'pending' ? t('community.review.held') : t('community.review.published') });
    void load();
  }

  async function deleteReview() {
    await callApi('DELETE', `${base}/review`);
    setMine(null);
    setText('');
    setChips({});
    void load();
  }

  async function more() {
    if (!reviews) return;
    const r = await callApi('GET', `${base}/reviews?page=${reviews.page + 1}`);
    if (r.ok) {
      const next = r.data as ReviewPage;
      setReviews({ ...next, items: [...reviews.items, ...next.items] });
    }
  }

  return (
    <section aria-labelledby="community" className="mt-8 border-t border-line pt-6">
      <h2 id="community" className="display-section">{t('community.title')}</h2>

      {summary && (
        <p className="mt-3" data-testid="community-summary">
          {summary.enoughRatings && summary.average !== null
            ? t('community.summary', { average: summary.average.toLocaleString(locale), count: summary.ratingCount })
            : t('community.notEnough', { count: summary.ratingCount })}
        </p>
      )}
      {summary && (
        <p className="mt-1 text-sm text-muted" data-testid="community-score">
          {summary.score != null && summary.confidence && summary.confidence !== 'none'
            ? t('community.score', { score: summary.score.toLocaleString(locale), confidence: t(confidenceKey(summary.confidence)) })
            : t('community.scoreNone')}{' '}
          <Link href={`/${locale}/rankings/method`} className="underline underline-offset-4">{t('community.scoreMethod')}</Link>
        </p>
      )}

      {signedIn === false && (
        <p className="mt-3 text-sm">
          <Link href="/login" className="underline underline-offset-4">{t('community.signIn')}</Link>
        </p>
      )}

      {signedIn && (
        <div className="mt-4 space-y-4">
          <fieldset>
            <legend className="label-caps text-muted">{t('community.yourRating')}</legend>
            <div className="mt-2 flex flex-wrap gap-2">
              {[1, 2, 3, 4, 5].map((n) => (
                <label key={n} className={`inline-flex min-h-11 min-w-11 cursor-pointer items-center justify-center rounded-control border px-3 text-sm focus-within:outline focus-within:outline-2 ${myStars === n ? 'border-ink bg-brand text-brand-fg' : 'border-line-strong'}`}>
                  <input type="radio" name="stars" value={n} checked={myStars === n} onChange={() => rate(n)} className="sr-only" />
                  <span aria-hidden="true">{'★'.repeat(n)}</span>
                  <span className="sr-only">{t('community.starsLabel', { count: n })}</span>
                </label>
              ))}
              {myStars !== null && <Button type="button" variant="secondary" onClick={unrate}>{t('community.removeRating')}</Button>}
            </div>
          </fieldset>

          {nickname === null ? (
            <form onSubmit={saveNickname} className="max-w-sm space-y-3">
              <TextField label={t('community.nickname')} hint={t('community.nicknameHint')} value={nick} maxLength={24} onChange={(e) => setNick(e.target.value)} />
              <Button type="submit">{t('community.nicknameSave')}</Button>
            </form>
          ) : (
            <p className="text-sm text-muted">{t('community.writingAs', { name: nickname })}</p>
          )}

          {nickname !== null && myStars !== null && mine?.status !== 'hidden' && (
            <form onSubmit={saveReview} className="max-w-prose space-y-3">
              <label className="flex flex-col gap-1">
                <span className="label-caps text-muted">{t('community.reviewLabel')}</span>
                <textarea value={text} onChange={(e) => setText(e.target.value)} rows={5} maxLength={1500} className="rounded-control border border-line-strong bg-surface px-3 py-2 text-base text-ink" />
                <span className="text-xs text-muted">{t('community.reviewHint')}</span>
              </label>
              <div className="grid gap-3 sm:grid-cols-2">
                {Object.entries(CHIPS).map(([group, values]) => (
                  <label key={group} className="flex flex-col gap-1 text-sm">
                    <span className="label-caps text-muted">{t(`community.chip.${group}` as MessageKey)}</span>
                    <select value={chips[group] ?? ''} onChange={(e) => setChips({ ...chips, [group]: e.target.value })} className="min-h-11 rounded-control border border-line-strong bg-surface px-3 text-ink">
                      <option value="">{t('community.chip.none')}</option>
                      {values.map((v) => <option key={v} value={v}>{t(`community.chip.${group}.${v}` as MessageKey)}</option>)}
                    </select>
                  </label>
                ))}
              </div>
              <div className="flex flex-wrap gap-3">
                <Button type="submit">{mine ? t('community.reviewUpdate') : t('community.reviewSubmit')}</Button>
                {mine && <Button type="button" variant="secondary" onClick={deleteReview}>{t('community.reviewDelete')}</Button>}
              </div>
            </form>
          )}

          {mine && (
            <p className="text-sm text-muted" role="status">
              {t(`community.status.${mine.status}` as MessageKey)}
              {mine.reason ? ` ${t('community.status.reason', { reason: t(`community.report.reason.${mine.reason}` as MessageKey) })}` : ''}
            </p>
          )}
          {mine?.status === 'hidden' && <Button type="button" variant="secondary" onClick={deleteReview}>{t('community.reviewDelete')}</Button>}
        </div>
      )}

      {message && <div className="mt-4"><Alert kind={message.kind}>{message.text}</Alert></div>}

      <h3 className="label-caps mt-8 text-muted">{t('community.reviews')}</h3>
      {reviews && reviews.items.length === 0 && <p className="mt-2 text-sm text-muted">{t('community.noReviews')}</p>}
      <ul className="mt-2 space-y-4">
        {reviews?.items.map((r) => (
          <li key={r.id} className="border-t border-line py-4">
            <p className="font-medium">
              {r.nickname}
              {r.stars !== null && <span className="ml-3 text-sm text-muted">{t('community.starsLabel', { count: r.stars })}</span>}
            </p>
            <p className="mt-2 max-w-prose whitespace-pre-line">{r.text}</p>
            {r.chips.length > 0 && (
              <ul className="mt-2 flex flex-wrap gap-2">
                {r.chips.map((c) => <li key={c} className="rounded-control border border-line px-3 py-1 text-xs">{chipLabel(c, t)}</li>)}
              </ul>
            )}
            <ReportButton targetType="review" targetId={r.id} />
          </li>
        ))}
      </ul>
      {reviews && reviews.items.length < reviews.total && <Button type="button" variant="secondary" onClick={more} className="mt-4">{t('community.more')}</Button>}
    </section>
  );
}
