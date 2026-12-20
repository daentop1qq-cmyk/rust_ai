import React, { useEffect, useState } from 'react';
import {
  Paper,
  Typography,
  Stack,
  Button,
  Box,
  Slide,
  Dialog,
  DialogTitle,
  DialogContent,
  DialogActions,
  Switch,
  FormControlLabel,
  Divider
} from '@mui/material';
import { CookieConsentState } from '../../services/storageService.ts';
import { useApp } from '../../context/AppContext.tsx';

export const CookieConsentBanner: React.FC = () => {
  const { consent, updateConsent, isConsentModalOpen, setIsConsentModalOpen } = useApp();
  const [analyticsEnabled, setAnalyticsEnabled] = useState(consent.analytics);

  useEffect(() => {
    setAnalyticsEnabled(consent.analytics);
  }, [consent.analytics]);

  const handleAcceptAll = () => {
    const next: CookieConsentState = {
      isPreferenceDecided: true,
      functional: true,
      analytics: true,
      advertisement: false
    };
    updateConsent(next);
  };

  const handleDeclineAll = () => {
    const next: CookieConsentState = {
      isPreferenceDecided: true,
      functional: true,
      analytics: false,
      advertisement: false
    };
    updateConsent(next);
  };

  const handleSaveCustom = () => {
    const next: CookieConsentState = {
      isPreferenceDecided: true,
      functional: true,
      analytics: analyticsEnabled,
      advertisement: false
    };
    updateConsent(next);
    setIsConsentModalOpen(false);
  };

  if (consent.isPreferenceDecided) return null;

  return (
    <>
      <Slide direction="up" in={!isConsentModalOpen} mountOnEnter unmountOnExit>
        <Paper
          role="region"
          aria-label="Настройки хранилища и файлов cookie"
          elevation={6}
          sx={{
            position: 'fixed',
            bottom: { xs: 'max(16px, env(safe-area-inset-bottom))', sm: 24 },
            left: { xs: 16, sm: 24 },
            right: { xs: 16, sm: 24 },
            maxWidth: 800,
            mx: 'auto',
            p: 2.5,
            zIndex: (theme) => theme.zIndex.modal - 1,
            maxHeight: 'calc(100dvh - 32px)',
            overflowY: 'auto',
            borderRadius: 3,
            backgroundColor: 'background.paper',
            border: '1px solid',
            borderColor: 'divider',
            backdropFilter: 'blur(10px)'
          }}
        >
          <Box
            sx={{
              display: 'flex',
              flexDirection: { xs: 'column', md: 'row' },
              gap: 2,
              alignItems: { xs: 'stretch', md: 'center' },
              justifyContent: 'space-between'
            }}
          >
            <Box>
              <Typography variant="subtitle2" sx={{ fontWeight: 700, mb: 0.5 }}>
                Настройки хранилища и файлов cookie
              </Typography>
              <Typography variant="caption" sx={{ color: 'text.secondary', display: 'block' }}>
                Генетическая лаборатория использует локальное хранилище для ваших данных и настроек. Анонимная аналитика с приоритетом конфиденциальности включена по умолчанию; ниже её можно отключить.
              </Typography>
            </Box>

            <Box sx={{ display: 'flex', gap: 1, flexWrap: 'wrap' }}>
              <Button size="small" variant="contained" color="primary" onClick={handleAcceptAll}>
                Принять все
              </Button>
              <Button size="small" variant="outlined" onClick={handleDeclineAll}>
                Отклонить необязательные
              </Button>
              <Button size="small" variant="text" onClick={() => setIsConsentModalOpen(true)}>
                Настроить
              </Button>
            </Box>
          </Box>
        </Paper>
      </Slide>

      {/* Detailed Manage Consent Dialog */}
      <Dialog
        open={isConsentModalOpen}
        onClose={() => setIsConsentModalOpen(false)}
        maxWidth="xs"
        fullWidth
      >
        <DialogTitle sx={{ fontWeight: 700 }}>Настройки файлов cookie</DialogTitle>
        <DialogContent dividers>
          <Stack spacing={2}>
            <Box>
              <FormControlLabel
                control={<Switch checked disabled />}
                label={<Typography variant="subtitle2" sx={{ fontWeight: 700 }}>Обязательные</Typography>}
              />
              <Typography variant="caption" sx={{ color: 'text.secondary', display: 'block', pl: 4 }}>
                Необходимы для основных функций приложения и управления памятью.
              </Typography>
            </Box>

            <Divider />

            <Box>
              <FormControlLabel
                control={
                  <Switch
                    checked
                    disabled
                  />
                }
                label={<Typography variant="subtitle2" sx={{ fontWeight: 700 }}>Функциональное хранилище</Typography>}
              />
              <Typography variant="caption" sx={{ color: 'text.secondary', display: 'block', pl: 4 }}>
                Нужно для сохранения планов растений, избранных клонов и координат калибровки OCR. Отклонение необязательных файлов cookie не удаляет эти данные.
              </Typography>
            </Box>

            <Divider />

            <Box>
              <FormControlLabel
                control={
                  <Switch
                    checked={analyticsEnabled}
                    onChange={(e) => setAnalyticsEnabled(e.target.checked)}
                  />
                }
                label={<Typography variant="subtitle2" sx={{ fontWeight: 700 }}>Аналитика и телеметрия</Typography>}
              />
              <Typography variant="caption" sx={{ color: 'text.secondary', display: 'block', pl: 4 }}>
                Анонимная телеметрия использования помогает улучшать надёжность и производительность. Отключите её, чтобы отказаться от сбора данных.
              </Typography>
            </Box>
          </Stack>
        </DialogContent>
        <DialogActions sx={{ p: 2 }}>
          <Button variant="contained" onClick={handleSaveCustom}>
            Сохранить настройки
          </Button>
        </DialogActions>
      </Dialog>
    </>
  );
};
