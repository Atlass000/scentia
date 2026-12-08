// app/(tabs)/finder.tsx
import { useState } from 'react';
import { ScrollView, View, Text, TouchableOpacity, StyleSheet, Alert } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';
import { router } from 'expo-router';
import * as Haptics from 'expo-haptics';
import Toast from 'react-native-toast-message';
import { useFinderStore, useAuthStore } from '../../src/store';
import { searchFragrances, saveSearchHistory } from '../../src/services/fragranceService';
import { NOTE_FAMILIES, noteLabel } from '../../src/services/notes';
import { usePlanLimits } from '../../src/hooks/usePlanLimits';
import SearchLoader from '../../src/components/common/SearchLoader';
import { colors, spacing, typography } from '../../src/theme';
import { t } from '../../src/i18n';

export default function FinderScreen() {
  const [openCategory, setOpenCategory] = useState<string | null>(NOTE_FAMILIES[0]?.id ?? null);
  const { selectedNotes, preference, toggleNote, setPreference, setResults, setSearching, isSearching, getSearchParams } = useFinderStore();
  const { user } = useAuthStore();
  const { canSearch, searchesLeft, isPremium, maxSearchesPerDay, maxSearchesPerMonth } = usePlanLimits();

  async function handleFind() {
    if (!selectedNotes.length) {
      Toast.show({ type: 'info', text1: t('pick_a_note') });
      return;
    }
    if (!canSearch) {
      Alert.alert(
        t('limit_title'),
        isPremium ? t('limit_body_paid') : t('limit_body_free', maxSearchesPerDay, maxSearchesPerMonth),
        [{ text: t('later'), style: 'cancel' }, { text: t('upgrade'), onPress: () => router.push('/checkout') }]
      );
      return;
    }
    await Haptics.impactAsync(Haptics.ImpactFeedbackStyle.Medium);
    setSearching(true);
    try {
      const params = getSearchParams();
      const results = await searchFragrances(params);
      setResults(results);
      if (user) await saveSearchHistory(user.uid, params, results).catch(() => {});
      router.push('/results');
    } catch (e: any) {
      const msg = e?.code === 'functions/resource-exhausted' && e?.message ? e.message : t('err_generic');
      Toast.show({ type: 'error', text1: msg });
    } finally {
      setSearching(false);
    }
  }

  if (isSearching) return <SearchLoader />;

  return (
    <SafeAreaView style={s.container} edges={['top']}>
      <ScrollView showsVerticalScrollIndicator={false} contentContainerStyle={s.scroll}>
        <View style={s.header}>
          <Text style={s.eyebrow}>{t('finder_label')}</Text>
          <Text style={s.title}>Compose your{'\n'}<Text style={s.italic}>signature.</Text></Text>
          {!isPremium && (
            <TouchableOpacity style={s.limitBadge} onPress={() => router.push('/checkout')}>
              <Text style={s.limitText}>{t('searches_left', searchesLeft)}</Text>
            </TouchableOpacity>
          )}
        </View>

        {/* Step 1 */}
        <View style={s.step}>
          <View style={s.stepHead}><Text style={s.stepNum}>01</Text><View><Text style={s.stepTitle}>{t('finder_choose_notes')}</Text><Text style={s.stepSub}>{t('finder_choose_sub')}</Text></View></View>
          {NOTE_FAMILIES.map(cat => (
            <View key={cat.id}>
              <TouchableOpacity style={s.catRow} onPress={() => setOpenCategory(openCategory === cat.id ? null : cat.id)} activeOpacity={0.7}>
                <Text style={s.catLabel}>{cat.icon}  {cat.label}</Text>
                <Text style={s.catArrow}>{openCategory === cat.id ? '↑' : '↓'}</Text>
              </TouchableOpacity>
              {openCategory === cat.id && (
                <View style={s.noteGrid}>
                  {cat.notes.map(note => {
                    const sel = selectedNotes.includes(note.id);
                    return (
                      <TouchableOpacity key={note.id} style={[s.chip, sel && s.chipSel]} onPress={() => { toggleNote(note.id); Haptics.selectionAsync(); }} activeOpacity={0.8}
                        accessibilityRole="checkbox" accessibilityState={{ checked: sel }}>
                        <Text style={[s.chipText, sel && s.chipTextSel]}>{note.label}</Text>
                      </TouchableOpacity>
                    );
                  })}
                </View>
              )}
            </View>
          ))}
          {selectedNotes.length > 0 && (
            <View style={s.selRow}>
              <Text style={s.selCount}>{t('selected_count', selectedNotes.length)}</Text>
              <Text style={s.selList}>{selectedNotes.slice(0, 5).map(noteLabel).join(' · ')}{selectedNotes.length > 5 ? ` +${selectedNotes.length - 5}` : ''}</Text>
            </View>
          )}
        </View>

        {/* Step 2 — intensity and season arrive with the phase-3 engine; until then they are not shown. */}
        <View style={s.step}>
          <View style={s.stepHead}><Text style={s.stepNum}>02</Text><View><Text style={s.stepTitle}>{t('finder_prefs')}</Text><Text style={s.stepSub}>{t('finder_prefs_sub')}</Text></View></View>
          <Text style={s.prefLabel}>{t('type_label')}</Text>
          <View style={s.chipRow}>
            {(['both', 'niche', 'designer'] as const).map(p => (
              <TouchableOpacity key={p} style={[s.chip, preference === p && s.chipSel]} onPress={() => setPreference(p)} activeOpacity={0.8}>
                <Text style={[s.chipText, preference === p && s.chipTextSel]}>{p === 'both' ? t('type_both') : p === 'niche' ? t('type_niche') : t('type_designer')}</Text>
              </TouchableOpacity>
            ))}
          </View>
          <Text style={s.soon}>{t('finder_more_soon')}</Text>
        </View>

        <View style={s.findWrap}>
          <TouchableOpacity style={[s.findBtn, (!canSearch || !selectedNotes.length) && s.findBtnOff]} onPress={handleFind} activeOpacity={0.85}>
            <Text style={s.findBtnText}>{t('finder_discover')}</Text>
          </TouchableOpacity>
          <TouchableOpacity onPress={() => router.push('/suggest')} style={s.suggest}>
            <Text style={s.suggestText}>{t('suggest_cta')}</Text>
          </TouchableOpacity>
        </View>
      </ScrollView>
    </SafeAreaView>
  );
}

const s = StyleSheet.create({
  container: { flex: 1, backgroundColor: colors.cream },
  scroll: { paddingBottom: 60 },
  header: { padding: spacing.lg, backgroundColor: colors.white, borderBottomWidth: 1, borderBottomColor: colors.border },
  eyebrow: { ...typography.label, color: colors.accent, marginBottom: 10 },
  title: { fontFamily: 'Georgia', fontSize: 30, color: colors.black },
  italic: { fontStyle: 'italic', color: colors.accent },
  limitBadge: { marginTop: 12, borderWidth: 1, borderColor: colors.border, paddingVertical: 8, paddingHorizontal: 12, alignSelf: 'flex-start' },
  limitText: { fontSize: 11, color: colors.mid },
  step: { marginTop: 1, backgroundColor: colors.white, padding: spacing.lg },
  stepHead: { flexDirection: 'row', alignItems: 'center', gap: 14, marginBottom: spacing.lg, paddingBottom: spacing.md, borderBottomWidth: 1, borderBottomColor: colors.border },
  stepNum: { fontFamily: 'Georgia', fontSize: 40, color: 'rgba(0,0,0,0.06)', lineHeight: 44 },
  stepTitle: { fontSize: 11, letterSpacing: 3, textTransform: 'uppercase', color: colors.charcoal },
  stepSub: { fontSize: 12, color: colors.mid, marginTop: 2 },
  catRow: { flexDirection: 'row', justifyContent: 'space-between', alignItems: 'center', paddingVertical: 13, borderBottomWidth: 1, borderBottomColor: colors.border },
  catLabel: { fontSize: 12, letterSpacing: 1, color: colors.charcoal },
  catArrow: { fontSize: 14, color: colors.light },
  noteGrid: { flexDirection: 'row', flexWrap: 'wrap', gap: 6, paddingVertical: 14 },
  chip: { borderWidth: 1, borderColor: colors.border, paddingVertical: 8, paddingHorizontal: 14 },
  chipSel: { backgroundColor: colors.black, borderColor: colors.black },
  chipText: { fontSize: 12, color: colors.mid },
  chipTextSel: { color: colors.white },
  selRow: { marginTop: spacing.md, paddingTop: spacing.md, borderTopWidth: 1, borderTopColor: colors.border },
  selCount: { ...typography.label, color: colors.accent, marginBottom: 6 },
  selList: { fontSize: 12, color: colors.mid, lineHeight: 18 },
  sliderRow: { marginBottom: spacing.xl },
  sliderTop: { flexDirection: 'row', justifyContent: 'space-between', marginBottom: 10 },
  sliderLabel: { fontSize: 12, color: colors.charcoal },
  sliderVal: { fontFamily: 'Georgia', fontSize: 18, color: colors.charcoal },
  sliderTrackWrap: { flexDirection: 'row', alignItems: 'center', gap: 8, marginBottom: 10 },
  sliderTrack: { flex: 1, height: 2, backgroundColor: colors.border, overflow: 'hidden' },
  sliderFill: { height: '100%', backgroundColor: colors.black },
  sliderEnd: { fontSize: 10, color: colors.light, minWidth: 30, textAlign: 'center' },
  sliderBtns: { flexDirection: 'row', gap: 4 },
  sliderBtn: { flex: 1, height: 28, alignItems: 'center', justifyContent: 'center', borderWidth: 1, borderColor: colors.border },
  sliderBtnSel: { backgroundColor: colors.black, borderColor: colors.black },
  sliderBtnText: { fontSize: 10, color: colors.mid },
  sliderBtnTextSel: { color: colors.white },
  prefLabel: { ...typography.label, color: colors.mid, marginBottom: 10 },
  chipRow: { flexDirection: 'row', flexWrap: 'wrap', gap: 7 },
  findWrap: { margin: spacing.lg },
  findBtn: { backgroundColor: colors.black, paddingVertical: 18, alignItems: 'center' },
  findBtnOff: { backgroundColor: colors.mid },
  findBtnText: { ...typography.label, color: colors.white, letterSpacing: 3 },
  soon: { fontSize: 11, color: colors.light, fontStyle: 'italic', marginTop: spacing.md },
  suggest: { alignItems: 'center', paddingVertical: spacing.md },
  suggestText: { fontSize: 12, color: colors.mid, textDecorationLine: 'underline' },
});
