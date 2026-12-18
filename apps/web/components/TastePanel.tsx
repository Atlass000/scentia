'use client';

import Link from 'next/link';
import { useEffect, useState } from 'react';
import { callApi } from '@/client/api';
import type { NotesResponse } from '@/client/catalog';
import { Alert } from '@/components/ui/Alert';
import { Button } from '@/components/ui/Button';
import { useI18n } from '@/i18n/client';
import type { MessageKey } from '@/i18n/translate';

type Profile = {
  likedNotes: string[];
  avoidedNotes: string[];
  likedFamilies: string[];
  strength: string | null;
  seasons: string[];
  quizAnswers: string[];
};
type TasteState = { profile: Profile | null; canSave: boolean };

const empty: Profile = { likedNotes: [], avoidedNotes: [], likedFamilies: [], strength: null, seasons: [], quizAnswers: [] };
const groups = ['fresh', 'sweet', 'woody', 'floral', 'spicy'] as const;
const strengths = ['light', 'moderate', 'strong'] as const;
const seasonIds = ['spring', 'summer', 'autumn', 'winter'] as const;
const groupKey = { fresh: 'taste.group.fresh', sweet: 'taste.group.sweet', woody: 'taste.group.woody', floral: 'taste.group.floral', spicy: 'taste.group.spicy', none: 'taste.group.none' } as const satisfies Record<string, MessageKey>;
const strengthKey = { light: 'taste.q5.light', moderate: 'taste.q5.moderate', strong: 'taste.q5.strong' } as const satisfies Record<string, MessageKey>;
const seasonKey = { spring: 'taste.q2.spring', summer: 'taste.q2.summer', autumn: 'taste.q2.autumn', winter: 'taste.q2.winter' } as const satisfies Record<string, MessageKey>;
const singleQuestions = [
  { title: 'taste.q1', options: [['daily', 'taste.q1.daily'], ['evening', 'taste.q1.evening'], ['special', 'taste.q1.special']] },
  { title: 'taste.q2', options: [['spring', 'taste.q2.spring'], ['summer', 'taste.q2.summer'], ['autumn', 'taste.q2.autumn'], ['winter', 'taste.q2.winter'], ['any', 'taste.q2.any']] },
] as const satisfies readonly { title: MessageKey; options: readonly (readonly [string, MessageKey])[] }[];

function toggle(list: string[], id: string): string[] {
  return list.includes(id) ? list.filter((x) => x !== id) : [...list, id];
}

export function TastePanel({ onSaved }: { onSaved: () => void }) {
  const { t, locale } = useI18n();
  const [vocab, setVocab] = useState<NotesResponse | null>(null);
  const [state, setState] = useState<'loading' | 'error' | 'ready'>('loading');
  const [canSave, setCanSave] = useState(false);
  const [form, setForm] = useState<Profile>(empty);
  const [message, setMessage] = useState<{ kind: 'success' | 'error' | 'info'; text: string; plans?: boolean } | null>(null);
  const [quiz, setQuiz] = useState<{ step: number; answers: string[][] } | null>(null);
  const [pick, setPick] = useState('');

  useEffect(() => {
    let cancelled = false;
    Promise.all([callApi('GET', '/api/v1/me/taste'), callApi('GET', `/api/v1/notes?lang=${locale}`)]).then(([taste, notes]) => {
      if (cancelled) return;
      if (!taste.ok || !notes.ok) return setState('error');
      const data = taste.data as TasteState;
      setVocab(notes.data as NotesResponse);
      setCanSave(data.canSave);
      if (data.profile) setForm(data.profile);
      setState('ready');
    });
    return () => {
      cancelled = true;
    };
  }, [locale]);

  if (state === 'loading') return <p className="mt-6" role="status">{t('taste.loading')}</p>;
  if (state === 'error' || !vocab) return <div className="mt-6"><Alert kind="error">{t('taste.error')}</Alert></div>;

  const names = new Map(vocab.notes.map((n) => [n.id, n.name]));
  const familyNames = new Map(vocab.families.map((f) => [f.id, f.name]));
  const nameOf = (id: string) => names.get(id) ?? id;

  async function save() {
    setMessage(null);
    if (form.likedNotes.some((n) => form.avoidedNotes.includes(n))) return setMessage({ kind: 'error', text: t('taste.overlap') });
    const result = await callApi('PUT', '/api/v1/me/taste', { ...form, strength: form.strength || null });
    if (result.ok) {
      setMessage({ kind: 'success', text: t('taste.saved') });
      return onSaved();
    }
    const body = result.data as { code?: string } | null;
    if (result.status === 403 && body?.code === 'plan_required') return setMessage({ kind: 'info', text: t('taste.planRequired'), plans: true });
    setMessage({ kind: 'error', text: t('taste.invalid') });
  }

  async function remove() {
    setMessage(null);
    const result = await callApi('DELETE', '/api/v1/me/taste');
    if (!result.ok) return setMessage({ kind: 'error', text: t('taste.error') });
    setForm(empty);
    setMessage({ kind: 'success', text: t('taste.deleted') });
    onSaved();
  }

  async function finishQuiz(answers: string[][]) {
    const at = (i: number) => answers[i] ?? [];
    const flat = [at(0)[0] ?? '', at(1)[0] ?? '', at(2).join('+'), at(3).join('+') || 'none', at(4)[0] ?? ''];
    const result = await callApi('POST', '/api/v1/me/taste/quiz', { answers: flat });
    setQuiz(null);
    if (!result.ok) return setMessage({ kind: 'error', text: t('taste.invalid') });
    const s = result.data as Omit<Profile, 'quizAnswers'>;
    setForm({ ...s, quizAnswers: flat });
    setMessage({ kind: 'info', text: t('taste.quizDone') });
  }

  function addNote(side: 'likedNotes' | 'avoidedNotes') {
    if (!pick) return;
    const other = side === 'likedNotes' ? 'avoidedNotes' : 'likedNotes';
    setForm((f) => ({ ...f, [side]: f[side].includes(pick) ? f[side] : [...f[side], pick], [other]: f[other].filter((x) => x !== pick) }));
    setPick('');
  }

  const chips = (side: 'likedNotes' | 'avoidedNotes') =>
    form[side].length === 0 ? (
      <p className="text-sm text-muted">{t('taste.none')}</p>
    ) : (
      <ul className="flex flex-wrap gap-2">
        {form[side].map((id) => (
          <li key={id}>
            <button
              type="button"
              className="inline-flex min-h-11 items-center gap-1 rounded-control border border-line-strong px-3 text-sm"
              aria-label={t('taste.remove', { name: nameOf(id) })}
              onClick={() => setForm((f) => ({ ...f, [side]: f[side].filter((x) => x !== id) }))}
            >
              {nameOf(id)} <span aria-hidden="true">×</span>
            </button>
          </li>
        ))}
      </ul>
    );

  return (
    <section aria-labelledby="taste-title" className="mt-6 space-y-5 rounded-control border border-line bg-surface-raised p-4">
      <div>
        <h2 id="taste-title" className="text-xl font-semibold">{t('taste.title')}</h2>
        <p className="mt-1 max-w-prose text-sm text-muted">{t('taste.intro')}</p>
      </div>

      {quiz ? (
        <QuizStep
          step={quiz.step}
          answers={quiz.answers}
          onChange={(answers) => setQuiz({ ...quiz, answers })}
          onBack={() => setQuiz(quiz.step === 0 ? null : { ...quiz, step: quiz.step - 1 })}
          onNext={() => (quiz.step === 4 ? finishQuiz(quiz.answers) : setQuiz({ ...quiz, step: quiz.step + 1 }))}
        />
      ) : (
        <Button variant="secondary" type="button" onClick={() => setQuiz({ step: 0, answers: [[], [], [], [], []] })}>
          {t('taste.quizStart')}
        </Button>
      )}

      {message && (
        <div className="space-y-2">
          <Alert kind={message.kind}>{message.text}</Alert>
          {message.plans && <Link href={`/${locale}/pricing`} className="inline-flex min-h-11 items-center underline underline-offset-4">{t('taste.seePlans')}</Link>}
        </div>
      )}

      <div className="space-y-2">
        <label htmlFor="taste-note" className="block text-sm font-medium">{t('taste.addNote')}</label>
        <div className="flex flex-wrap gap-2">
          <select id="taste-note" value={pick} onChange={(e) => setPick(e.target.value)} className="min-h-11 rounded-control border border-line-strong bg-surface px-3">
            <option value="" />
            {vocab.families.map((fam) => (
              <optgroup key={fam.id} label={fam.name}>
                {vocab.notes.filter((n) => n.family === fam.id).map((n) => <option key={n.id} value={n.id}>{n.name}</option>)}
              </optgroup>
            ))}
          </select>
          <Button variant="secondary" type="button" disabled={!pick} onClick={() => addNote('likedNotes')}>{t('taste.addLiked')}</Button>
          <Button variant="secondary" type="button" disabled={!pick} onClick={() => addNote('avoidedNotes')}>{t('taste.addAvoided')}</Button>
        </div>
      </div>

      <div><h3 className="mb-1 text-sm font-medium">{t('taste.liked')}</h3>{chips('likedNotes')}</div>
      <div><h3 className="mb-1 text-sm font-medium">{t('taste.avoided')}</h3>{chips('avoidedNotes')}</div>

      <fieldset>
        <legend className="mb-1 text-sm font-medium">{t('taste.families')}</legend>
        <div className="flex flex-wrap gap-x-4">
          {vocab.families.map((f) => (
            <label key={f.id} className="inline-flex min-h-11 items-center gap-2">
              <input type="checkbox" checked={form.likedFamilies.includes(f.id)} onChange={() => setForm({ ...form, likedFamilies: toggle(form.likedFamilies, f.id) })} />
              {familyNames.get(f.id)}
            </label>
          ))}
        </div>
      </fieldset>

      <fieldset>
        <legend className="mb-1 text-sm font-medium">{t('taste.strength')}</legend>
        <div className="flex flex-wrap gap-x-4">
          <label className="inline-flex min-h-11 items-center gap-2">
            <input type="radio" name="taste-strength" checked={!form.strength} onChange={() => setForm({ ...form, strength: null })} />
            {t('taste.strengthAny')}
          </label>
          {strengths.map((s) => (
            <label key={s} className="inline-flex min-h-11 items-center gap-2">
              <input type="radio" name="taste-strength" checked={form.strength === s} onChange={() => setForm({ ...form, strength: s })} />
              {t(strengthKey[s])}
            </label>
          ))}
        </div>
      </fieldset>

      <fieldset>
        <legend className="mb-1 text-sm font-medium">{t('taste.seasons')}</legend>
        <div className="flex flex-wrap gap-x-4">
          {seasonIds.map((s) => (
            <label key={s} className="inline-flex min-h-11 items-center gap-2">
              <input type="checkbox" checked={form.seasons.includes(s)} onChange={() => setForm({ ...form, seasons: toggle(form.seasons, s) })} />
              {t(seasonKey[s])}
            </label>
          ))}
        </div>
      </fieldset>

      <div className="flex flex-wrap gap-2">
        <Button type="button" onClick={save} aria-describedby={canSave ? undefined : 'taste-plan-note'}>{t('taste.save')}</Button>
        <Button type="button" variant="secondary" onClick={remove}>{t('taste.delete')}</Button>
      </div>
      {!canSave && <p id="taste-plan-note" className="text-sm text-muted">{t('taste.planRequired')}</p>}
    </section>
  );
}

function QuizStep({ step, answers, onChange, onBack, onNext }: {
  step: number;
  answers: string[][];
  onChange: (answers: string[][]) => void;
  onBack: () => void;
  onNext: () => void;
}) {
  const { t } = useI18n();
  const current = answers[step] ?? [];
  const set = (value: string[]) => onChange(answers.map((a, i) => (i === step ? value : a)));
  const multi = step === 2 || step === 3;
  const titles: MessageKey[] = ['taste.q1', 'taste.q2', 'taste.q3', 'taste.q4', 'taste.q5'];
  let options: (readonly [string, MessageKey])[];
  if (step < 2) options = [...(singleQuestions[step]?.options ?? [])];
  else if (step === 4) options = strengths.map((s) => [s, strengthKey[s]] as const);
  else options = [...groups.map((g) => [g, groupKey[g]] as const), ...(step === 3 ? [['none', groupKey.none] as const] : [])];
  const ready = current.length > 0;

  function choose(id: string) {
    if (!multi) return set([id]);
    if (id === 'none') return set(current.includes('none') ? [] : ['none']);
    const without = current.filter((x) => x !== 'none');
    if (without.includes(id)) return set(without.filter((x) => x !== id));
    if (without.length >= 3) return;
    set([...without, id]);
  }

  return (
    <fieldset className="space-y-2">
      <legend className="text-base font-medium">{t(titles[step] ?? 'taste.q1')}</legend>
      <p className="text-sm text-muted">{t('taste.quizStep', { n: step + 1 })}</p>
      {multi && <p className="text-sm text-muted">{t('taste.quizMax')}</p>}
      <div className="flex flex-col">
        {options.map(([id, key]) => (
          <label key={id} className="inline-flex min-h-11 items-center gap-2">
            <input
              type={multi ? 'checkbox' : 'radio'}
              name={`quiz-${step}`}
              checked={current.includes(id)}
              onChange={() => choose(id)}
            />
            {t(key)}
          </label>
        ))}
      </div>
      <div className="flex gap-2 pt-2">
        <Button type="button" variant="secondary" onClick={onBack}>{t('taste.back')}</Button>
        <Button type="button" disabled={!ready} onClick={onNext}>{step === 4 ? t('taste.finish') : t('taste.next')}</Button>
      </div>
    </fieldset>
  );
}
