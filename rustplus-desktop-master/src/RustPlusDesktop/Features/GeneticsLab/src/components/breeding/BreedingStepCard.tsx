import React from 'react';
import {
  Paper,
  Box,
  Typography,
  Checkbox,
  FormControlLabel,
  Button,
  Chip
} from '@mui/material';
import CheckCircleIcon from '@mui/icons-material/CheckCircle';
import { BreedingSessionStep } from '../../services/storageService.ts';
import { GeneticsSequence } from '../common/GeneticsSequence.tsx';

interface BreedingStepCardProps {
  step: BreedingSessionStep;
  stepIndex: number;
  totalSteps: number;
  isCurrent: boolean;
  onToggleCenterPlanted: (planted: boolean) => void;
  onToggleSurroundingPlanted: (planted: boolean) => void;
  onCompleteStep: () => void;
}

export const BreedingStepCard: React.FC<BreedingStepCardProps> = ({
  step,
  stepIndex,
  totalSteps,
  isCurrent,
  onToggleCenterPlanted,
  onToggleSurroundingPlanted,
  onCompleteStep
}) => {
  const isReadyToComplete = (step.centerSaplingString ? step.isCenterPlanted : true) && step.isSurroundingPlanted;

  return (
    <Paper
      variant="outlined"
      sx={{
        p: 2.5,
        backgroundColor: step.isCompleted ? 'var(--gl-tint-green)' : isCurrent ? 'var(--gl-panel-header-bg)' : 'var(--gl-panel-bg)',
        border: '1.5px solid',
        borderColor: step.isCompleted ? 'var(--gl-success)' : isCurrent ? 'var(--gl-primary)' : 'var(--gl-border)',
        borderRadius: '6px',
        display: 'flex',
        flexDirection: 'column',
        gap: 2,
        opacity: isCurrent || step.isCompleted ? 1 : 0.6
      }}
    >
      {/* Header */}
      <Box sx={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center' }}>
        <Box sx={{ display: 'flex', alignItems: 'center', gap: 1 }}>
          <Chip
            size="small"
            label={step.isCompleted ? '✓ ГОТОВО' : isCurrent ? `ТЕКУЩИЙ · ШАГ ${stepIndex + 1}/${totalSteps}` : `ШАГ ${stepIndex + 1}/${totalSteps}`}
            sx={{
              fontWeight: 800,
              fontSize: '0.72rem',
              backgroundColor: step.isCompleted ? 'rgba(76, 175, 80, 0.2)' : isCurrent ? 'rgba(var(--gl-primary-rgb), 0.2)' : 'var(--gl-border-subtle)',
              color: step.isCompleted ? 'var(--gl-success)' : isCurrent ? 'var(--gl-primary)' : 'var(--gl-text-muted)',
              border: '1px solid',
              borderColor: step.isCompleted ? 'var(--gl-success)' : isCurrent ? 'var(--gl-primary)' : 'var(--gl-surface-hover)'
            }}
          />

          <Typography variant="caption" sx={{ color: 'var(--gl-text-secondary)', fontWeight: 700 }}>
            ПОКОЛЕНИЕ {step.generationIndex} · СКРЕЩИВАНИЕ
          </Typography>
        </Box>

        <Typography variant="caption" sx={{ color: 'var(--gl-success)', fontWeight: 800, fontFamily: 'monospace' }}>
          Вероятность: {(step.chance * 100).toFixed(0)}%
        </Typography>
      </Box>

      {/* Target Outcome of this Step */}
      <Box sx={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', p: 1.5, backgroundColor: 'var(--gl-panel-bg)', border: '1px solid var(--gl-surface)', borderRadius: '4px' }}>
        <Typography variant="caption" sx={{ color: 'var(--gl-text-muted)', fontWeight: 700 }}>
          РЕЗУЛЬТАТ ШАГА:
        </Typography>
        <GeneticsSequence genes={step.targetGeneString} size="medium" showConnectors={true} />
      </Box>

      {/* Planting Instructions */}
      <Box sx={{ display: 'flex', flexDirection: 'column', gap: 1.5 }}>
        {/* Step 1: Center plant */}
        {step.centerSaplingString && (
          <Box sx={{ p: 1.25, backgroundColor: 'var(--gl-input-bg)', border: '1px solid var(--gl-surface)', borderRadius: '4px' }}>
            <FormControlLabel
              control={
                <Checkbox
                  checked={step.isCenterPlanted}
                  onChange={(e) => onToggleCenterPlanted(e.target.checked)}
                  disabled={!isCurrent}
                  color="primary"
                />
              }
              label={
                <Box sx={{ display: 'flex', alignItems: 'center', gap: 1, flexWrap: 'wrap' }}>
                  <Typography variant="body2" sx={{ fontWeight: 700, color: 'var(--gl-text-primary)' }}>
                    1. Посадите <strong>ЦЕНТРАЛЬНОЕ</strong> растение:
                  </Typography>
                  <GeneticsSequence genes={step.centerSaplingString} size="small" />
                </Box>
              }
            />
          </Box>
        )}

        {/* Step 2: Surrounding plants */}
        <Box sx={{ p: 1.25, backgroundColor: 'var(--gl-input-bg)', border: '1px solid var(--gl-surface)', borderRadius: '4px' }}>
          <FormControlLabel
            control={
              <Checkbox
                checked={step.isSurroundingPlanted}
                onChange={(e) => onToggleSurroundingPlanted(e.target.checked)}
                disabled={!isCurrent}
                color="primary"
              />
            }
            label={
              <Typography variant="body2" sx={{ fontWeight: 700, color: 'var(--gl-text-primary)' }}>
                2. Посадите <strong>СОСЕДНИЕ</strong> клоны ({step.surroundingSaplingsStrings.length} черенков):
              </Typography>
            }
          />

          <Box sx={{ display: 'flex', flexDirection: 'column', gap: 0.5, pl: 4, pt: 1 }}>
            {step.surroundingSaplingsStrings.map((genes, pIdx) => {
              const isFirst = step.priorityWinningIndices?.includes(pIdx);
              const isSecond = step.priorityLosingIndices?.includes(pIdx);

              return (
                <Box key={pIdx} sx={{ display: 'flex', alignItems: 'center', gap: 1 }}>
                  <Typography variant="caption" sx={{ color: 'var(--gl-text-muted)', minWidth: 16 }}>
                    #{pIdx + 1}
                  </Typography>
                  <GeneticsSequence genes={genes} size="small" />
                  {isFirst && (
                    <Typography variant="caption" sx={{ color: 'var(--gl-success)', fontWeight: 800, fontFamily: 'monospace' }}>
                      (посадить первым)
                    </Typography>
                  )}
                  {isSecond && (
                    <Typography variant="caption" sx={{ color: 'var(--gl-error)', fontWeight: 800, fontFamily: 'monospace' }}>
                      (посадить вторым)
                    </Typography>
                  )}
                </Box>
              );
            })}
          </Box>
        </Box>

        <Typography variant="caption" sx={{ color: 'var(--gl-text-muted)', fontStyle: 'italic', pl: 1 }}>
          3. Дождитесь, пока все растения в Rust достигнут стадии <strong>скрещивания</strong>, затем срежьте черенки с центрального растения!
        </Typography>
      </Box>

      {/* Action Button */}
      {isCurrent && !step.isCompleted && (
        <Button
          variant="contained"
          color="success"
          size="medium"
          onClick={onCompleteStep}
          disabled={!isReadyToComplete}
          startIcon={<CheckCircleIcon sx={{ fontSize: 18 }} />}
          sx={{ fontWeight: 800, py: 1 }}
        >
          {stepIndex + 1 === totalSteps ? 'ЗАВЕРШИТЬ МАРШРУТ РАЗВЕДЕНИЯ' : 'ПЕРЕЙТИ К СЛЕДУЮЩЕМУ ПОКОЛЕНИЮ'}
        </Button>
      )}
    </Paper>
  );
};
