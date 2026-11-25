// app/suggest.tsx — "Can't find a fragrance? Suggest it."
// Goes to catalogSubmissions; an admin reviews it (reviewSubmission) before it
// enters the catalog. Nothing here is shown to other users until approved.
import { useState } from 'react';
import { View, Text, TextInput, TouchableOpacity, ActivityIndicator, KeyboardAvoidingView, Platform, ScrollView } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';
import { router } from 'expo-router';
import Toast from 'react-native-toast-message';
import { useAuthStore } from '../src/store';
import { suggestFragrance } from '../src/services/fragranceService';
import { useTheme } from '../src/hooks/useTheme';
import { t } from '../src/i18n';

const splitNotes = (s: string) => s.split(',').map((n) => n.trim()).filter(Boolean).slice(0, 30);

export default function SuggestScreen() {
  const { user } = useAuthStore();
  const { colors: c, spacing: sp } = useTheme();
  const [name, setName] = useState('');
  const [house, setHouse] = useState('');
  const [year, setYear] = useState('');
  const [notes, setNotes] = useState('');
  const [url, setUrl] = useState('');
  const [comment, setComment] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [sending, setSending] = useState(false);

  async function submit() {
    setError(null);
    if (!user) { Toast.show({ type: 'info', text1: t('sign_in_to_save') }); return; }
    if (!name.trim() || !house.trim()) { setError(t('suggest_required')); return; }
    const y = year.trim() ? parseInt(year.trim(), 10) : undefined;
    if (y !== undefined && (!Number.isInteger(y) || y < 1700 || y > 2100)) { setError(t('suggest_bad_year')); return; }
    setSending(true);
    try {
      const noteList = splitNotes(notes);
      await suggestFragrance(user.uid, {
        name: name.trim().slice(0, 200),
        house: house.trim().slice(0, 200),
        ...(y ? { year: y } : {}),
        ...(noteList.length ? { notes: { top: [], heart: noteList, base: [] } } : {}),
        ...(url.trim() ? { url: url.trim().slice(0, 500) } : {}),
        ...(comment.trim() ? { comment: comment.trim().slice(0, 1000) } : {}),
      });
      Toast.show({ type: 'success', text1: t('suggest_thanks') });
      router.back();
    } catch {
      setError(t('err_generic'));
    } finally {
      setSending(false);
    }
  }

  const input = { borderBottomWidth: 1, borderBottomColor: c.border, paddingVertical: 12, fontSize: 15, color: c.black, backgroundColor: 'transparent' } as const;
  const fields: { label: string; value: string; set: (v: string) => void; keyboard?: 'default' | 'number-pad' | 'url'; multiline?: boolean }[] = [
    { label: t('suggest_name'), value: name, set: setName },
    { label: t('suggest_house'), value: house, set: setHouse },
    { label: t('suggest_year'), value: year, set: setYear, keyboard: 'number-pad' },
    { label: t('suggest_notes'), value: notes, set: setNotes, multiline: true },
    { label: t('suggest_url'), value: url, set: setUrl, keyboard: 'url' },
    { label: t('suggest_comment'), value: comment, set: setComment, multiline: true },
  ];

  return (
    <SafeAreaView style={{ flex: 1, backgroundColor: c.background }} edges={['top']}>
      <KeyboardAvoidingView style={{ flex: 1 }} behavior={Platform.OS === 'ios' ? 'padding' : undefined}>
        <ScrollView contentContainerStyle={{ padding: sp.lg, paddingBottom: 60 }} keyboardShouldPersistTaps="handled">
          <TouchableOpacity onPress={() => router.back()} style={{ marginBottom: sp.lg }} accessibilityLabel="Close">
            <Text style={{ fontSize: 16, color: c.mid }}>✕</Text>
          </TouchableOpacity>
          <Text style={{ fontFamily: 'Georgia', fontSize: 28, color: c.black, marginBottom: 8 }}>{t('suggest_title')}</Text>
          <Text style={{ fontSize: 13, color: c.mid, lineHeight: 20, marginBottom: sp.xl }}>{t('suggest_sub')}</Text>

          {fields.map((f) => (
            <View key={f.label} style={{ marginBottom: sp.lg }}>
              <Text style={{ fontSize: 10, letterSpacing: 2, textTransform: 'uppercase', color: c.mid, marginBottom: 4 }}>{f.label}</Text>
              <TextInput
                style={[input, f.multiline && { minHeight: 60, textAlignVertical: 'top' }]}
                value={f.value}
                onChangeText={(v) => { f.set(v); setError(null); }}
                keyboardType={f.keyboard ?? 'default'}
                autoCapitalize={f.keyboard === 'url' ? 'none' : 'words'}
                multiline={f.multiline}
                accessibilityLabel={f.label}
              />
            </View>
          ))}

          {error && <Text style={{ fontSize: 13, color: c.error, marginBottom: sp.md }}>{error}</Text>}

          <TouchableOpacity
            style={{ backgroundColor: c.black, paddingVertical: 18, alignItems: 'center', opacity: sending ? 0.6 : 1 }}
            onPress={submit}
            disabled={sending}
          >
            {sending ? <ActivityIndicator color={c.surface} /> : (
              <Text style={{ fontSize: 11, letterSpacing: 3, textTransform: 'uppercase', color: c.surface }}>{t('suggest_submit')}</Text>
            )}
          </TouchableOpacity>
        </ScrollView>
      </KeyboardAvoidingView>
    </SafeAreaView>
  );
}
