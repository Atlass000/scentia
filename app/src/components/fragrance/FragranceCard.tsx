// src/components/fragrance/FragranceCard.tsx
import { useState } from 'react';
import { View, Text, TouchableOpacity, StyleSheet, Linking, Alert } from 'react-native';
import * as Haptics from 'expo-haptics';
import Toast from 'react-native-toast-message';
import { useAuthStore, useFavoritesStore } from '../../store';
import { saveFavorite, removeFavorite } from '../../services/fragranceService';
import { noteLabels } from '../../services/notes';
import { router } from 'expo-router';
import { getAffiliateLinks, trackAffiliateClick } from '../../services/affiliateService';
import { usePlanLimits } from '../../hooks/usePlanLimits';
import type { Fragrance } from '../../services/fragranceService';
import { colors, spacing, typography } from '../../theme';
import { t } from '../../i18n';

interface Props {
  fragrance: Fragrance;
  compact?: boolean;
  showRemove?: boolean;
  /** Search context: which picked notes this fragrance contains. */
  match?: { matched: number; total: number };
  onPress?: () => void;
}

/** One line under the name: year · concentration · niche/designer — only what the source gave. */
export function metaLine(f: Fragrance): string {
  return [f.year, f.concentration, f.category === 'niche' ? 'Niche' : f.category === 'designer' ? 'Designer' : undefined]
    .filter(Boolean)
    .join(' · ');
}

export function SourceAttribution({ fragrance }: { fragrance: Fragrance }) {
  if (!fragrance.sources?.length) return null;
  return (
    <View style={s.sources}>
      {fragrance.sources.map((src) => (
        <TouchableOpacity
          key={`${src.source}:${src.sourceId}`}
          disabled={!src.url}
          onPress={() => src.url && Linking.openURL(src.url)}
          accessibilityRole={src.url ? 'link' : undefined}
        >
          <Text style={s.sourceText}>{t('source_label')}: {src.attribution}{src.url ? ' ↗' : ''}</Text>
        </TouchableOpacity>
      ))}
    </View>
  );
}

export function NotePyramidView({ fragrance }: { fragrance: Fragrance }) {
  if (fragrance.legacy && fragrance.legacyNotes) {
    const l = fragrance.legacyNotes;
    const legacyRows: [string, string][] = [[t('tier_top'), l.top], [t('tier_heart'), l.heart], [t('tier_base'), l.base]];
    return (
      <View style={s.pyramid}>
        <Text style={s.label}>{t('note_pyramid')}</Text>
        {legacyRows.filter(([, n]) => !!n).map(([tier, n]) => (
          <View key={tier} style={s.tier}><Text style={s.tierName}>{tier}</Text><Text style={s.tierNotes}>{n}</Text></View>
        ))}
        <Text style={s.legacy}>{t('legacy_favorite')}</Text>
      </View>
    );
  }
  const rows: [string, string[]][] = [
    [t('tier_top'), fragrance.notes.top],
    [t('tier_heart'), fragrance.notes.heart],
    [t('tier_base'), fragrance.notes.base],
    [t('tier_notes'), fragrance.notes.untiered],
  ];
  const visible = rows.filter(([, ids]) => ids.length > 0);
  if (!visible.length) return null;
  return (
    <View style={s.pyramid}>
      <Text style={s.label}>{t('note_pyramid')}</Text>
      {visible.map(([tier, ids]) => (
        <View key={tier} style={s.tier}><Text style={s.tierName}>{tier}</Text><Text style={s.tierNotes}>{noteLabels(ids)}</Text></View>
      ))}
    </View>
  );
}

export default function FragranceCard({ fragrance, compact = false, match, onPress }: Props) {
  const { user } = useAuthStore();
  const { isFavorite, addFavorite, removeFavorite: removeFromStore, favorites } = useFavoritesStore();
  const { maxFavorites, isPremium } = usePlanLimits();
  const [saving, setSaving] = useState(false);
  const [showBuy, setShowBuy] = useState(false);
  const favorited = isFavorite(fragrance.id);
  const affiliateLinks = getAffiliateLinks(fragrance.name, fragrance.house);
  const meta = metaLine(fragrance);

  async function handleFavorite() {
    if (!user) { Toast.show({ type: 'info', text1: t('sign_in_to_save') }); return; }
    if (!isPremium && !favorited && favorites.length >= maxFavorites) {
      Alert.alert(t('favorites_limit_title'), t('favorites_limit_body', maxFavorites),
        [{ text: t('later'), style: 'cancel' }, { text: t('upgrade'), onPress: () => router.push('/checkout') }]);
      return;
    }
    await Haptics.impactAsync(Haptics.ImpactFeedbackStyle.Light);
    setSaving(true);
    try {
      if (favorited) {
        await removeFavorite(user.uid, fragrance.id);
        removeFromStore(fragrance.id);
        Toast.show({ type: 'success', text1: t('removed_favorite') });
      } else {
        await saveFavorite(user.uid, fragrance);
        addFavorite(fragrance);
        Toast.show({ type: 'success', text1: t('saved_favorite') });
      }
    } catch { Toast.show({ type: 'error', text1: t('could_not_save') }); }
    finally { setSaving(false); }
  }

  async function removeLegacy() {
    if (!user) return;
    await removeFavorite(user.uid, fragrance.id);
    removeFromStore(fragrance.id);
  }

  async function openBuyLink(store: string, url: string) {
    await trackAffiliateClick(fragrance.name, store, user?.uid);
    Linking.openURL(url);
  }

  return (
    <View style={s.card}>
      <View style={s.header}>
        <TouchableOpacity style={{ flex: 1 }} onPress={onPress} disabled={!onPress} activeOpacity={0.7}>
          {!!meta && <Text style={s.type}>{meta}</Text>}
          <Text style={s.name}>{fragrance.name}</Text>
          <Text style={s.house}>{fragrance.house}</Text>
          {match && <Text style={s.match}>{t('match_notes', match.matched, match.total)}</Text>}
        </TouchableOpacity>
        {fragrance.legacy ? (
          user && (
            <TouchableOpacity style={s.heart} onPress={removeLegacy} accessibilityLabel={t('removed_favorite')}>
              <Text style={s.heartIcon}>✕</Text>
            </TouchableOpacity>
          )
        ) : (
          <TouchableOpacity style={[s.heart, favorited && s.heartActive]} onPress={handleFavorite} disabled={saving}
            accessibilityLabel={favorited ? t('removed_favorite') : t('saved_favorite')}>
            <Text style={[s.heartIcon, favorited && s.heartIconActive]}>{favorited ? '♥' : '♡'}</Text>
          </TouchableOpacity>
        )}
      </View>

      <NotePyramidView fragrance={fragrance} />

      {!compact && !fragrance.legacy && <>
        {fragrance.accords.length > 0 && (
          <View style={s.accords}>
            <Text style={s.label}>{t('main_accords')}</Text>
            {fragrance.accords.map(a => (
              <View key={a.name} style={s.accordRow}>
                <Text style={s.accordName}>{a.name}</Text>
                {typeof a.strength === 'number' && <>
                  <View style={s.accordTrack}><View style={[s.accordFill, { width: `${Math.max(0, Math.min(100, a.strength))}%` as any }]} /></View>
                  <Text style={s.accordNum}>{Math.round(a.strength)}</Text>
                </>}
              </View>
            ))}
          </View>
        )}

        {!!fragrance.description && <Text style={s.desc}>{fragrance.description}</Text>}

        {/* ── AFFILIATE BUY BUTTONS ── */}
        <View style={s.buySection}>
          <TouchableOpacity style={s.buyToggle} onPress={() => setShowBuy(v => !v)} activeOpacity={0.85}>
            <Text style={s.buyToggleText}>{showBuy ? t('hide_options') : t('find_this_fragrance')}</Text>
          </TouchableOpacity>
          {showBuy && (
            <View style={s.buyList}>
              {affiliateLinks.map(link => (
                <TouchableOpacity key={link.store} style={s.buyItem} onPress={() => openBuyLink(link.store, link.url)} activeOpacity={0.8}>
                  <View>
                    <Text style={s.buyItemLabel}>{link.label}</Text>
                    <Text style={s.buyItemSub}>via {link.store}</Text>
                  </View>
                  <Text style={s.buyArrow}>→</Text>
                </TouchableOpacity>
              ))}
              <Text style={s.disclosure}>{t('affiliate_disclosure')}</Text>
            </View>
          )}
        </View>

        <View style={s.reviews}>
          <Text style={s.label}>{t('community_reviews')}</Text>
          {/* Real community reviews arrive with the review feature (phase 5).
              We never show generated reviews as if real people wrote them. */}
          <Text style={s.reviewText}>{t('reviews_coming_soon')}</Text>
        </View>
      </>}

      <SourceAttribution fragrance={fragrance} />
    </View>
  );
}

const s = StyleSheet.create({
  card: { backgroundColor: colors.white, borderWidth: 1, borderColor: colors.border, padding: spacing.lg },
  header: { flexDirection: 'row', justifyContent: 'space-between', alignItems: 'flex-start', marginBottom: spacing.md },
  type: { fontSize: 9, letterSpacing: 4, textTransform: 'uppercase', color: colors.accent, marginBottom: 6 },
  name: { fontFamily: 'Georgia', fontSize: 22, color: colors.black, marginBottom: 2 },
  house: { fontSize: 12, color: colors.mid },
  heart: { width: 40, height: 40, alignItems: 'center', justifyContent: 'center', borderWidth: 1, borderColor: colors.border },
  heartActive: { backgroundColor: colors.black, borderColor: colors.black },
  heartIcon: { fontSize: 18, color: colors.mid },
  heartIconActive: { color: colors.white },
  longevityRow: { flexDirection: 'row', alignItems: 'center', gap: 10, marginBottom: spacing.md, flexWrap: 'wrap' },
  label: { fontSize: 10, letterSpacing: 3, textTransform: 'uppercase', color: colors.mid, marginBottom: 10 },
  longevityWord: { fontSize: 11, color: colors.mid, fontStyle: 'italic' },
  pyramid: { marginBottom: spacing.md },
  tier: { flexDirection: 'row', gap: 10, marginBottom: 7 },
  tierName: { fontSize: 10, letterSpacing: 2, textTransform: 'uppercase', color: colors.light, minWidth: 38, paddingTop: 2 },
  tierNotes: { flex: 1, fontSize: 12, color: colors.charcoal, fontStyle: 'italic', lineHeight: 18 },
  accords: { marginBottom: spacing.md },
  accordRow: { flexDirection: 'row', alignItems: 'center', gap: 10, marginBottom: 9 },
  accordName: { fontSize: 11, color: colors.mid, minWidth: 64 },
  accordTrack: { flex: 1, height: 2, backgroundColor: colors.border },
  accordFill: { height: '100%', backgroundColor: colors.black },
  accordNum: { fontFamily: 'Georgia', fontSize: 14, color: colors.mid, minWidth: 28, textAlign: 'right' },
  desc: { fontSize: 13, color: colors.mid, lineHeight: 20, fontStyle: 'italic', borderLeftWidth: 2, borderLeftColor: colors.accentLight, paddingLeft: 14, marginBottom: spacing.md },
  buySection: { marginBottom: spacing.md },
  buyToggle: { backgroundColor: colors.black, paddingVertical: 14, alignItems: 'center' },
  buyToggleText: { fontSize: 11, letterSpacing: 2, textTransform: 'uppercase', color: colors.white },
  buyList: { borderWidth: 1, borderTopWidth: 0, borderColor: colors.border },
  buyItem: { flexDirection: 'row', justifyContent: 'space-between', alignItems: 'center', padding: spacing.md, borderBottomWidth: 1, borderBottomColor: colors.border },
  buyItemLabel: { fontSize: 13, color: colors.charcoal },
  buyItemSub: { fontSize: 11, color: colors.mid, marginTop: 2 },
  buyArrow: { fontSize: 16, color: colors.mid },
  disclosure: { fontSize: 9, color: colors.light, padding: spacing.md, lineHeight: 14 },
  reviews: { borderTopWidth: 1, borderTopColor: colors.border, paddingTop: spacing.md },
  review: { paddingBottom: 12, marginBottom: 12 },
  reviewBorder: { borderBottomWidth: 1, borderBottomColor: colors.border },
  reviewTop: { flexDirection: 'row', justifyContent: 'space-between', alignItems: 'center', marginBottom: 5 },
  reviewer: { fontSize: 11, color: colors.charcoal },
  reviewText: { fontSize: 12, color: colors.mid, lineHeight: 18, fontStyle: 'italic' },
  match: { fontSize: 11, color: colors.accent, marginTop: 6 },
  legacy: { fontSize: 11, color: colors.light, fontStyle: 'italic', marginTop: 6 },
  sources: { borderTopWidth: 1, borderTopColor: colors.border, paddingTop: 10, marginTop: spacing.sm, gap: 4 },
  sourceText: { fontSize: 10, color: colors.light, lineHeight: 14 },
});
