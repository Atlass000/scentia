'use client';

import Link from 'next/link';
import { useRouter } from 'next/navigation';
import { useEffect, useState } from 'react';
import { AccountLibrary } from '@/components/AccountLibrary';
import { MyCollections } from '@/components/community/MyCollections';
import { MarketingCard } from '@/components/MarketingCard';
import { TwoFactorCard } from '@/components/TwoFactorCard';
import { PlanCard } from '@/components/PlanCard';
import { ReferralCard } from '@/components/ReferralCard';
import { AuthForm } from '@/components/AuthForm';
import { Button } from '@/components/ui/Button';
import { Container } from '@/components/ui/Container';
import { callApi } from '@/client/api';
import { useT } from '@/i18n/client';

type Me = { id: string; email: string; displayName: string };

export default function AccountPage() {
  const t = useT();
  const router = useRouter();
  const [me, setMe] = useState<Me | null>(null);

  useEffect(() => {
    callApi('GET', '/api/v1/me').then((r) => {
      if (r.ok) setMe(r.data as Me);
      else router.replace('/login');
    });
  }, [router]);

  async function logout() {
    await callApi('POST', '/api/v1/auth/logout');
    router.replace('/login');
  }

  if (!me) return <Container narrow><p role="status">{t('account.loading')}</p></Container>;

  return (
    <>
      <Container narrow>
        <h1 className="display-page">{t('account.hello', { name: me.displayName })}</h1>
        <p className="mt-1 text-muted">{me.email}</p>
        <Button variant="secondary" onClick={logout} className="mt-4">
          {t('account.signOut')}
        </Button>
        <p className="mt-4">
          <Link href="/for-you" className="underline underline-offset-4">{t('foryou.link')}</Link>
        </p>
      </Container>
      <PlanCard />
      <ReferralCard />
      <TwoFactorCard />
      <MarketingCard />
      <AccountLibrary />
      <MyCollections />
      <AuthForm
        headingLevel={2}
        showBackLink={false}
        title={t('account.change.title')}
        path="/api/v1/auth/change-password"
        submitLabel={t('account.change.submit')}
        fields={[
          { name: 'currentPassword', label: t('account.change.current'), type: 'password', autoComplete: 'current-password' },
          { name: 'newPassword', label: t('account.change.new'), type: 'password', autoComplete: 'new-password' },
        ]}
        onSuccess={() => t('account.change.done')}
      />
      <AuthForm
        headingLevel={2}
        title={t('account.delete.title')}
        intro={t('account.delete.intro')}
        path="/api/v1/me"
        method="DELETE"
        submitLabel={t('account.delete.submit')}
        fields={[{ name: 'password', label: t('account.delete.password'), type: 'password', autoComplete: 'current-password' }]}
        onSuccess={() => (
          <>
            {t('account.delete.done')} <Link href="/" className="underline">{t('form.back')}</Link>
          </>
        )}
      />
    </>
  );
}
