'use client';

import { Button } from '@/components/ui/Button';
import { useT } from '@/i18n/client';

export function Pager({ page, pageSize, total, onPage }: { page: number; pageSize: number; total: number; onPage: (page: number) => void }) {
  const t = useT();
  const pages = Math.max(1, Math.ceil(total / pageSize));
  return (
    <div className="mt-3 flex items-center gap-3 text-sm">
      <Button type="button" variant="secondary" disabled={page <= 1} onClick={() => onPage(page - 1)}>{t('admin.prev')}</Button>
      <span>{t('admin.page', { page, pages, total })}</span>
      <Button type="button" variant="secondary" disabled={page >= pages} onClick={() => onPage(page + 1)}>{t('admin.next')}</Button>
    </div>
  );
}
