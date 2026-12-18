import { ButtonLink } from '@/components/ui/Button';
import { getT } from '@/i18n/server';

export default async function Home() {
  const { t, locale } = await getT();
  return (
    <div className="mx-auto flex max-w-2xl flex-col items-center gap-6 px-6 py-24 text-center">
      <h1 className="text-5xl font-semibold tracking-tight">Scentia</h1>
      <p className="text-lg text-muted">{t('home.tagline')}</p>
      <div className="flex flex-wrap justify-center gap-3">
        <ButtonLink href={`/${locale}/finder`}>{t('home.cta')}</ButtonLink>
        <ButtonLink href="/login" variant="secondary">{t('nav.signIn')}</ButtonLink>
        <ButtonLink href="/register" variant="secondary">{t('nav.register')}</ButtonLink>
      </div>
    </div>
  );
}
