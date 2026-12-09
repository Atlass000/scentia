// app/fragrance/[id].tsx — detail of one catalog fragrance (id = catalog id)
import { useEffect, useRef } from 'react';
import {
  View, Text, TouchableOpacity,
  StyleSheet, Share, Animated, Linking, ActivityIndicator,
} from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';
import { useLocalSearchParams, router } from 'expo-router';
import { useQuery } from '@tanstack/react-query';
import * as Haptics from 'expo-haptics';
import Toast from 'react-native-toast-message';
import { useFinderStore, useAuthStore, useFavoritesStore } from '../../src/store';
import { saveFavorite, removeFavorite, getCatalogFragrance, Fragrance } from '../../src/services/fragranceService';
import { getAffiliateLinks } from '../../src/services/affiliateService';
import { noteLabels } from '../../src/services/notes';
import { metaLine, SourceAttribution } from '../../src/components/fragrance/FragranceCard';
import { colors, spacing, typography } from '../../src/theme';
import { t } from '../../src/i18n';

function useFragrance(id: string | undefined): { fragrance: Fragrance | null; loading: boolean } {
  const fromResults = useFinderStore((st) => st.results.find((r) => r.fragrance.id === id)?.fragrance);
  const fromFavorites = useFavoritesStore((st) => st.favorites.find((f) => f.id === id));
  const local = fromResults ?? fromFavorites ?? null;
  const { data, isLoading } = useQuery({
    queryKey: ['catalog', id],
    queryFn: () => getCatalogFragrance(id!),
    enabled: !!id && !local,
  });
  return { fragrance: local ?? data ?? null, loading: !local && isLoading };
}

export default function FragranceDetailScreen() {
  const { id } = useLocalSearchParams<{ id: string }>();
  const { user } = useAuthStore();
  const { isFavorite, addFavorite, removeFavorite: removeFromStore } = useFavoritesStore();
  const { fragrance, loading } = useFragrance(id);
  const fade = useRef(new Animated.Value(0)).current;

  useEffect(() => {
    Animated.timing(fade, { toValue: 1, duration: 500, useNativeDriver: true }).start();
  }, []);

  if (loading) {
    return <SafeAreaView style={s.container}><View style={s.notFound}><ActivityIndicator color={colors.mid} /></View></SafeAreaView>;
  }
  if (!fragrance) {
    return (
      <SafeAreaView style={s.container}>
        <View style={s.notFound}>
          <Text style={s.notFoundText}>Fragrance not found</Text>
          <TouchableOpacity onPress={() => router.back()}><Text style={s.backLink}>← Go back</Text></TouchableOpacity>
        </View>
      </SafeAreaView>
    );
  }

  const f = fragrance;
  const favorited = isFavorite(f.id);
  const affiliateLinks = getAffiliateLinks(f.name, f.house);
  const meta = metaLine(f);
  const tiers: [string, string[]][] = [
    [t('tier_top'), f.notes.top],
    [t('tier_heart'), f.notes.heart],
    [t('tier_base'), f.notes.base],
    [t('tier_notes'), f.notes.untiered],
  ];
  const visibleTiers = tiers.filter(([, ids]) => ids.length > 0);

  async function handleFavorite() {
    if (!user) { Toast.show({ type: 'info', text1: t('sign_in_to_save') }); return; }
    await Haptics.impactAsync(Haptics.ImpactFeedbackStyle.Light);
    try {
      if (favorited) {
        await removeFavorite(user.uid, f.id);
        removeFromStore(f.id);
        Toast.show({ type: 'success', text1: t('removed_favorite') });
      } else {
        await saveFavorite(user.uid, f);
        addFavorite(f);
        Toast.show({ type: 'success', text1: t('saved_favorite') });
      }
    } catch { Toast.show({ type: 'error', text1: t('could_not_save') }); }
  }

  async function handleShare() {
    await Haptics.impactAsync(Haptics.ImpactFeedbackStyle.Light);
    const notes = visibleTiers.map(([tier, ids]) => `${tier}: ${noteLabels(ids)}`).join('\n');
    try {
      await Share.share({
        message: `I just discovered ${f.name} by ${f.house} on Scentia.${notes ? `\n\n${notes}` : ''}`,
        title: `${f.name} — Scentia`,
      });
    } catch {}
  }

  return (
    <SafeAreaView style={s.container} edges={['top']}>
      <View style={s.headerBar}>
        <TouchableOpacity onPress={() => router.back()} style={s.closeBtn} accessibilityLabel="Close">
          <Text style={s.closeBtnText}>✕</Text>
        </TouchableOpacity>
        <View style={s.headerActions}>
          <TouchableOpacity onPress={handleShare} style={s.actionBtn}>
            <Text style={s.actionBtnText}>Share ↗</Text>
          </TouchableOpacity>
          {!f.legacy && (
            <TouchableOpacity onPress={handleFavorite} style={[s.actionBtn, favorited && s.actionBtnActive]}
              accessibilityLabel={favorited ? t('removed_favorite') : t('saved_favorite')}>
              <Text style={[s.actionBtnText, favorited && s.actionBtnTextActive]}>{favorited ? '♥' : '♡'}</Text>
            </TouchableOpacity>
          )}
        </View>
      </View>

      <Animated.ScrollView style={{ opacity: fade }} showsVerticalScrollIndicator={false} contentContainerStyle={s.scroll}>
        <View style={s.hero}>
          {!!meta && <Text style={s.heroType}>{meta}</Text>}
          <Text style={s.heroName}>{f.name}</Text>
          <Text style={s.heroHouse}>{f.house}</Text>
          {f.perfumers.length > 0 && <Text style={s.heroSub}>{f.perfumers.join(', ')}</Text>}
          {!!f.family && <Text style={s.heroSub}>{f.family}</Text>}
        </View>

        {visibleTiers.length > 0 && <>
          <View style={s.divider} />
          <View style={s.section}>
            <Text style={s.sectionTitle}>{t('note_pyramid')}</Text>
            <View style={s.pyramidViz}>
              {visibleTiers.map(([tier, ids], i) => (
                <View key={tier} style={[s.pyramidRow, { paddingHorizontal: Math.max(0, 2 - i) * 16 }]}>
                  <View style={s.pyramidBar}>
                    <Text style={s.pyramidTier}>{tier}</Text>
                    <Text style={s.pyramidNotes}>{noteLabels(ids)}</Text>
                  </View>
                </View>
              ))}
            </View>
          </View>
        </>}

        {f.legacy && (
          <View style={s.section}><Text style={s.reviewText}>{t('legacy_favorite')}</Text></View>
        )}

        {f.accords.length > 0 && <>
          <View style={s.divider} />
          <View style={s.section}>
            <Text style={s.sectionTitle}>{t('main_accords')}</Text>
            {f.accords.map(a => (
              <View key={a.name} style={s.accordRow}>
                <Text style={s.accordName}>{a.name}</Text>
                {typeof a.strength === 'number' && <>
                  <View style={s.accordTrack}><View style={[s.accordFill, { width: `${Math.max(0, Math.min(100, a.strength))}%` as any }]} /></View>
                  <Text style={s.accordNum}>{Math.round(a.strength)}</Text>
                </>}
              </View>
            ))}
          </View>
        </>}

        {!!f.description && <>
          <View style={s.divider} />
          <View style={s.section}>
            <Text style={s.description}>{f.description}</Text>
          </View>
        </>}

        <View style={s.divider} />
        <View style={s.section}>
          <Text style={s.sectionTitle}>{t('find_this_fragrance').replace(' →', '')}</Text>
          {affiliateLinks.map(link => (
            <TouchableOpacity key={link.store} style={s.buyRow} onPress={() => Linking.openURL(link.url)} activeOpacity={0.8}>
              <View>
                <Text style={s.buyStore}>{link.store}</Text>
                <Text style={s.buyLabel}>{link.label}</Text>
              </View>
              <Text style={s.buyArrow}>→</Text>
            </TouchableOpacity>
          ))}
          <Text style={s.affiliateNote}>{t('affiliate_disclosure')}</Text>
        </View>

        <View style={s.divider} />
        <View style={s.section}>
          <Text style={s.sectionTitle}>{t('community_reviews')}</Text>
          {/* Real community reviews arrive with the review feature (phase 5).
              We never show generated reviews as if real people wrote them. */}
          <Text style={s.reviewText}>{t('reviews_coming_soon')}</Text>
        </View>

        <View style={s.section}><SourceAttribution fragrance={f} /></View>
        <View style={{ height: 40 }} />
      </Animated.ScrollView>
    </SafeAreaView>
  );
}

const s = StyleSheet.create({
  container: { flex: 1, backgroundColor: colors.cream },
  headerBar: { flexDirection: 'row', justifyContent: 'space-between', alignItems: 'center', padding: spacing.md, paddingHorizontal: spacing.lg, backgroundColor: colors.cream, borderBottomWidth: 1, borderBottomColor: colors.border },
  closeBtn: { padding: 8 },
  closeBtnText: { fontSize: 16, color: colors.mid },
  headerActions: { flexDirection: 'row', gap: spacing.sm },
  actionBtn: { borderWidth: 1, borderColor: colors.border, paddingVertical: 8, paddingHorizontal: 14 },
  actionBtnActive: { backgroundColor: colors.black, borderColor: colors.black },
  actionBtnText: { fontSize: 12, color: colors.charcoal },
  actionBtnTextActive: { color: colors.white },
  scroll: { paddingBottom: 40 },
  hero: { padding: spacing.xl, paddingBottom: spacing.lg, backgroundColor: colors.white },
  heroSub: { fontSize: 12, color: colors.mid, marginTop: 6 },
  heroType: { fontSize: 9, letterSpacing: 4, textTransform: 'uppercase', color: colors.accent, marginBottom: 10 },
  heroName: { fontFamily: 'Georgia', fontSize: 38, color: colors.black, lineHeight: 44, marginBottom: 6 },
  heroHouse: { fontSize: 14, color: colors.mid },
  section: { padding: spacing.lg },
  sectionTitle: { fontSize: 10, letterSpacing: 3, textTransform: 'uppercase', color: colors.mid, marginBottom: 16 },
  divider: { height: 1, backgroundColor: colors.border },
  longevityRow: { flexDirection: 'row', alignItems: 'center', gap: 12, flexWrap: 'wrap' },
  label: { fontSize: 10, letterSpacing: 3, textTransform: 'uppercase', color: colors.mid },
  longevityText: { fontSize: 12, color: colors.mid, fontStyle: 'italic' },
  // Pyramid
  pyramidViz: { gap: 6 },
  pyramidRow: {},
  pyramidBar: { backgroundColor: colors.white, borderWidth: 1, borderColor: colors.border, padding: spacing.md, flexDirection: 'row', gap: 12, alignItems: 'flex-start' },
  pyramidTier: { fontSize: 10, letterSpacing: 2, textTransform: 'uppercase', color: colors.light, minWidth: 36, paddingTop: 2 },
  pyramidNotes: { flex: 1, fontSize: 13, color: colors.charcoal, fontStyle: 'italic', lineHeight: 18 },
  // Accords
  accordRow: { flexDirection: 'row', alignItems: 'center', gap: 12, marginBottom: 12 },
  accordName: { fontSize: 12, color: colors.mid, minWidth: 72 },
  accordTrack: { flex: 1, height: 2, backgroundColor: colors.border },
  accordFill: { height: '100%', backgroundColor: colors.black },
  accordNum: { fontFamily: 'Georgia', fontSize: 16, color: colors.mid, minWidth: 30, textAlign: 'right' },
  description: { fontSize: 14, color: colors.mid, lineHeight: 22, fontStyle: 'italic', borderLeftWidth: 2, borderLeftColor: colors.accentLight, paddingLeft: 16 },
  // Buy
  buyRow: { flexDirection: 'row', justifyContent: 'space-between', alignItems: 'center', paddingVertical: 14, borderBottomWidth: 1, borderBottomColor: colors.border },
  buyStore: { fontSize: 14, color: colors.charcoal, marginBottom: 2 },
  buyLabel: { fontSize: 11, color: colors.mid },
  buyArrow: { fontSize: 18, color: colors.mid },
  affiliateNote: { fontSize: 10, color: colors.light, marginTop: 10 },
  // Reviews
  review: { paddingVertical: 14 },
  reviewBorder: { borderBottomWidth: 1, borderBottomColor: colors.border },
  reviewTop: { flexDirection: 'row', justifyContent: 'space-between', alignItems: 'center', marginBottom: 6 },
  reviewer: { fontSize: 12, color: colors.charcoal },
  reviewText: { fontSize: 13, color: colors.mid, lineHeight: 20, fontStyle: 'italic' },
  // Not found
  notFound: { flex: 1, alignItems: 'center', justifyContent: 'center', gap: spacing.md },
  notFoundText: { fontFamily: 'Georgia', fontSize: 20, color: colors.charcoal },
  backLink: { fontSize: 13, color: colors.accent },
});
