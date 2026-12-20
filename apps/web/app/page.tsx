import type { Metadata } from 'next';
import Link from 'next/link';
import { Bottle } from '@/components/scene/Bottle';
import { Branches } from '@/components/scene/Branches';
import { Dahlia } from '@/components/scene/Dahlia';
import { Intro } from '@/components/scene/Intro';
import { ButtonLink } from '@/components/ui/Button';
import { getT } from '@/i18n/server';
import { pageMetadata } from '@/server/seo';

export async function generateMetadata(): Promise<Metadata> {
  const { t } = await getT();
  return pageMetadata({ path: '/', title: `Scentia: ${t('home.kicker')}`, description: t('meta.home') });
}

export default async function Home() {
  const { t, locale } = await getT();
  return (
    <>
      <Intro targetId="home-hero" />
      <section id="home-hero" className="scene-indigo relative isolate flex min-h-[calc(100svh-4.5rem)] items-center justify-center overflow-hidden px-5">
        <div className="intro-veil absolute inset-0 -z-10">
          <Branches className="h-full w-full" />
        </div>
        <div className="hero-vignette pointer-events-none absolute inset-0 -z-10" aria-hidden="true" />
        <div className="mx-auto flex max-w-5xl flex-col items-center gap-8 py-16 text-center">
          <p className="label-caps text-muted">{t('home.kicker')}</p>
          <h1 className="display-title">
            {t('home.title1')}
            <br />
            <em>{t('home.title2')}</em>
            <br />
            {t('home.title3')}
          </h1>
          <p className="max-w-md text-lg text-muted">{t('home.tagline')}</p>
          <div className="flex flex-wrap justify-center gap-3">
            <ButtonLink href={`/${locale}/finder`}>{t('home.cta')}</ButtonLink>
            <ButtonLink href="/login" variant="secondary">{t('nav.signIn')}</ButtonLink>
            <ButtonLink href="/register" variant="secondary">{t('nav.register')}</ButtonLink>
          </div>
        </div>
      </section>

      <section className="scene-violet relative isolate overflow-hidden px-[5%] py-16 md:py-24">
        <Dahlia className="absolute -bottom-[18%] -right-[30%] -z-10 w-[120%] max-w-none opacity-70 md:-bottom-[40%] md:-right-[12%] md:w-[58%]" />
        <Dahlia className="absolute -left-[40%] -top-[8%] -z-10 hidden w-[60%] max-w-none opacity-50 md:-left-[16%] md:-top-[34%] md:block md:w-[44%]" />
        <div className="mx-auto grid max-w-6xl gap-px bg-line md:grid-cols-2">
          <div className="flex min-h-[26rem] items-center justify-center bg-surface p-10 md:min-h-[34rem]">
            <Bottle house="Scentia" name={t('scene.bottleFinder')} className="h-72 w-auto md:h-96" />
          </div>
          <div className="flex min-h-[22rem] flex-col justify-center gap-5 bg-surface-raised p-10 md:min-h-[34rem]">
            <p className="label-caps text-muted">{t('home.panel1.kicker')}</p>
            <h2 className="display-title-md">{t('home.panel1.title')}</h2>
            <p className="max-w-md text-muted">{t('home.panel1.text')}</p>
            <Link href={`/${locale}/finder`} className="label-caps inline-flex min-h-11 items-center self-start border-b border-ink hover:text-accent">{t('home.cta')}</Link>
          </div>
          <div className="order-4 flex min-h-[22rem] flex-col justify-center gap-5 bg-surface-raised p-10 md:order-3 md:min-h-[34rem]">
            <p className="label-caps text-muted">{t('home.panel2.kicker')}</p>
            <h2 className="display-title-md">{t('home.panel2.title')}</h2>
            <p className="max-w-md text-muted">{t('home.panel2.text')}</p>
            <Link href={`/${locale}/catalog`} className="label-caps inline-flex min-h-11 items-center self-start border-b border-ink hover:text-accent">{t('home.panel2.link')}</Link>
          </div>
          <div className="order-3 flex min-h-[26rem] items-center justify-center bg-surface p-10 md:order-4 md:min-h-[34rem]">
            <Bottle house="Scentia" name={t('scene.bottleCatalog')} className="h-72 w-auto md:h-96" />
          </div>
        </div>
      </section>

      <section className="scene-teal relative isolate overflow-hidden px-[5%] py-28 text-center md:py-40">
        <Dahlia className="absolute left-1/2 top-1/2 -z-10 w-[160%] max-w-none -translate-x-1/2 -translate-y-1/2 opacity-45 md:w-[75%]" />
        <p className="display-title">
          {t('home.closing1')}
          <br />
          <em>{t('home.closing2')}</em>
        </p>
      </section>
    </>
  );
}
