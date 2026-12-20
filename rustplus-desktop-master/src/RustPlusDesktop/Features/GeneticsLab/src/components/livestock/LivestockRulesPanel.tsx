import React from 'react';
import { Box, Paper, Stack, Typography } from '@mui/material';
import {
  BIOFUEL_SECONDS_PER_DUNG,
  GENE_LEVELS,
  GeneLevel,
  HARDINESS_FULL_CONDITION,
  INBRED_EFFECT,
  LEVEL_LABEL,
  LIVESTOCK_BASE as B,
  LivestockGene,
  geneMultiplier
} from '../../domain/livestock/livestockGenes.ts';
import { formatDuration } from '../../domain/livestock/stats.ts';
import { LEVEL_COLOR } from './LivestockGeneBadges.tsx';

const panelSx = { backgroundColor: 'var(--gl-panel-bg)', borderColor: 'var(--gl-border)', borderRadius: '6px' };

const round1 = (value: number) => String(Math.round(value * 10) / 10);
const m = (gene: LivestockGene, level: GeneLevel) => geneMultiplier(gene, level);
const fleecesPerHour = (level: GeneLevel) => 3600 / (B.gatherCooldownSeconds / m('Y', level));
const milk = (level: GeneLevel) => Math.max(1, Math.round(B.milkPerGather * m('Y', level)));
const dungPerHour = (level: GeneLevel) => 3600 / (B.dungIntervalSeconds / m('D', level));

/** Gene effects at Bad / Ok / Good, from the same values the animal stats use. */
const GENE_ROWS: Array<{ gene: LivestockGene; label: string; value: (level: GeneLevel) => string }> = [
  { gene: 'L', label: 'Продолжительность жизни взрослого животного', value: (l) => formatDuration(B.lifespanHours * 3600 * m('L', l)) },
  { gene: 'Y', label: 'Молоко за одну дойку', value: (l) => String(milk(l)) },
  { gene: 'Y', label: 'Молоко в час', value: (l) => round1(milk(l) * fleecesPerHour(l)) },
  { gene: 'Y', label: 'Шерсть за одну стрижку', value: (l) => String(Math.floor(B.woolPerFleece * m('Y', l) + 1e-9)) },
  { gene: 'Y', label: 'Шерсть в час', value: (l) => round1(Math.floor(B.woolPerFleece * m('Y', l) + 1e-9) * fleecesPerHour(l)) },
  { gene: 'Y', label: 'Восстановление молока / шерсти', value: (l) => formatDuration(B.gatherCooldownSeconds / m('Y', l)) },
  { gene: 'F', label: 'Перерыв между спариваниями самца', value: (l) => formatDuration(B.maleBreedingCooldownSeconds / m('F', l)) },
  { gene: 'F', label: 'Перерыв самки после рождения детёныша', value: (l) => formatDuration(B.femaleCooldownAfterBirthSeconds / m('F', l)) },
  { gene: 'F', label: 'Вероятность двойни', value: (l) => (l === 'high' ? `${B.goodFertilityTwinChance * 100}%` : '0%') },
  { gene: 'H', label: 'Минимум для полного здоровья', value: (l) => `${Math.round(HARDINESS_FULL_CONDITION[l] * 100)}%` },
  { gene: 'D', label: 'Интервал появления навоза у взрослых', value: (l) => formatDuration(B.dungIntervalSeconds / m('D', l)) }
];

const TRUST_LADDER: Array<{ seconds: number; name: string; effect: string }> = [
  { seconds: 5, name: 'Знакомство', effect: 'Любопытные животные (примерно каждое пятое) начинают следовать за вами.' },
  { seconds: 30, name: 'Привыкание', effect: 'Бык перестаёт атаковать вас.' },
  { seconds: 300, name: 'Привязанность', effect: 'Наденьте поводок и назначьте шкаф инструментов домом. Теперь животное приручено для всех.' },
  { seconds: 900, name: 'Стадо', effect: 'Бык защищает вас.' }
];

/** The livestock rules in one place: taming, trust, gene values, inbreeding and dung. */
export const LivestockRulesPanel: React.FC = () => {
  const goodDungAdults = Math.ceil(3600 / BIOFUEL_SECONDS_PER_DUNG / dungPerHour('high') - 1e-9);
  return (
    <Stack spacing={1.5}>
      <Section title="Приручение">
        Животное считается <b>приручённым</b>, когда хотя бы один игрок провёл в пределах 20 м от него <b>5 минут</b>. До этого оно не взрослеет, не размножается, не оставляет навоз и не даёт молоко. Дикое животное, с которым никто не наладил контакт, не развивается. Любой телёнок или ягнёнок взрослеет примерно за <b>1 час</b>, независимо от долголетия.
      </Section>

      <Section title="Доверие (время в радиусе 20 м на игрока)">
        <Box sx={{ display: 'grid', gridTemplateColumns: 'auto auto 1fr', columnGap: 1.5, rowGap: 0.5, mt: 0.5 }}>
          {TRUST_LADDER.map((step) => (
            <React.Fragment key={step.name}>
              <Typography variant="body2" sx={{ fontFamily: 'monospace', fontWeight: 800, textAlign: 'right' }}>
                {formatDuration(step.seconds)}
              </Typography>
              <Typography variant="body2" sx={{ fontWeight: 800, color: 'var(--gl-text-primary)' }}>
                {step.name}
              </Typography>
              <Typography variant="body2" sx={{ color: 'var(--gl-text-secondary)' }}>
                {step.effect}
              </Typography>
            </React.Fragment>
          ))}
        </Box>
        <Typography variant="caption" sx={{ display: 'block', mt: 1, color: 'var(--gl-text-muted)' }}>
          Доверие накапливается максимум 16 минут на игрока. Удар по животному отнимает 1 минуту доверия (30 секунд — если рядом его стадо). В течение 45 секунд после удара доверие животного к вам считается нулевым.
        </Typography>
      </Section>

      <Section title="Влияние генов">
        <Box sx={{ display: 'grid', gridTemplateColumns: 'auto minmax(0, 1fr) repeat(3, auto)', columnGap: 1.5, rowGap: 0.5, alignItems: 'center' }}>
          <Box />
          <Box />
          {GENE_LEVELS.map((level) => (
            <Typography key={level} variant="caption" sx={{ fontWeight: 800, textAlign: 'right', color: LEVEL_COLOR[level] }}>
              {LEVEL_LABEL[level]}
            </Typography>
          ))}
          {GENE_ROWS.map((row) => (
            <React.Fragment key={row.label}>
              <Typography variant="caption" sx={{ fontFamily: 'monospace', fontWeight: 800, color: 'var(--gl-text-muted)' }}>
                {row.gene}
              </Typography>
              <Typography variant="body2" sx={{ color: 'var(--gl-text-secondary)' }}>
                {row.label}
              </Typography>
              {GENE_LEVELS.map((level) => (
                <Typography key={level} variant="body2" sx={{ fontFamily: 'monospace', fontWeight: 700, textAlign: 'right', whiteSpace: 'nowrap' }}>
                  {row.value(level)}
                </Typography>
              ))}
            </React.Fragment>
          ))}
        </Box>
      </Section>

      <Section title="Близкородственное скрещивание">
        У близкородственного животного все гены работают с коэффициентом <b>x{INBRED_EFFECT}</b>: овца с хорошим геном даёт 11 единиц шерсти вместо 16, количество молока от хорошей коровы округляется до 1, а продолжительность жизни составляет{' '}
        {GENE_LEVELS.map((l) => formatDuration(B.lifespanHours * 3600 * geneMultiplier('L', l, true))).join(' / ')}. При этом животное всё равно передаёт потомству свои хорошие копии генов.
      </Section>

      <Section title="Навоз и биотопливо">
        Взрослые коровы, быки и овцы оставляют навоз, телята и ягнята — нет. Навоз служит топливом для генератора биотоплива, который сжигает одну единицу каждые{' '}
        {BIOFUEL_SECONDS_PER_DUNG} с ({Math.round(3600 / BIOFUEL_SECONDS_PER_DUNG)} в час). В стопке помещается до 100 единиц, поэтому полная загрузка 3 ячеек работает 3 часа. Для непрерывной работы одного генератора нужно около <b>{goodDungAdults}</b> взрослых животных с хорошим геном навоза.
      </Section>

      <Section title="Продажа">
        Животное должно быть взрослым, не беременным и живым. Отведите его на поводке к торговцу скотом.
      </Section>
    </Stack>
  );
};

const Section: React.FC<{ title: string; children: React.ReactNode }> = ({ title, children }) => (
  <Paper variant="outlined" sx={{ ...panelSx, p: { xs: 1.5, sm: 2 } }}>
    <Typography variant="overline" sx={{ color: 'var(--gl-text-muted)', fontWeight: 900, display: 'block', lineHeight: 1.6 }}>
      {title}
    </Typography>
    <Typography component="div" variant="body2" sx={{ color: 'var(--gl-text-secondary)' }}>
      {children}
    </Typography>
  </Paper>
);
