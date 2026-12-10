import { Container } from '@/components/ui/Container';
import { getT } from '@/i18n/server';

// Layout shell only: real data arrives with the catalog work. The slug is never rendered as HTML.
export default async function FragrancePage({ params }: { params: Promise<{ slug: string }> }) {
  const { slug } = await params;
  const { t } = await getT();
  return (
    <Container>
      <h1 className="text-3xl font-semibold tracking-tight">{t('fragrance.title')}</h1>
      <p className="mt-1 text-sm text-muted">{slug.slice(0, 80)}</p>
      <p className="mt-3 text-muted">{t('fragrance.intro')}</p>
    </Container>
  );
}
