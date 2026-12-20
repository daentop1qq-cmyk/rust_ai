import React from 'react';
import {
  Dialog,
  DialogTitle,
  DialogContent,
  DialogActions,
  Typography,
  Box,
  Button
} from '@mui/material';
import { useApp } from '../../context/AppContext.tsx';
import { Sapling } from '../../domain/genetics/Sapling.ts';
import { SaplingGeneRepr } from '../common/SaplingGeneRepr.tsx';

const SAMPLE_SCAN_SAPLING = new Sapling('XGGWYX');

export const ScannerGuideModal: React.FC = () => {
  const {
    isScannerGuideOpen,
    setIsScannerGuideOpen,
    startScanner
  } = useApp();

  const handleStartScan = async () => {
    setIsScannerGuideOpen(false);
    await startScanner();
  };

  return (
    <Dialog
      open={isScannerGuideOpen}
      onClose={() => setIsScannerGuideOpen(false)}
      maxWidth="sm"
      fullWidth
      slotProps={{
        paper: {
          sx: {
            backgroundColor: 'var(--gl-panel-header-bg)',
            border: '1px solid var(--gl-border)',
            borderRadius: '4px',
            color: 'var(--gl-text-primary)',
            maxHeight: '90vh'
          }
        }
      }}
    >
      <DialogTitle
        sx={{
          m: 0,
          p: '20px 24px 12px',
          fontWeight: 800,
          fontFamily: 'var(--font-family-mono)',
          color: 'var(--gl-text-primary)',
          fontSize: '1.25rem'
        }}
      >
        Как сканировать растения в Rust?
      </DialogTitle>

      <DialogContent
        sx={{
          p: '12px 24px 20px',
          display: 'flex',
          flexDirection: 'column',
          gap: 2,
          fontFamily: 'var(--font-family-mono)',
          fontSize: '0.85rem',
          lineHeight: 1.6,
          color: 'var(--gl-text-secondary)'
        }}
      >
        {/* Step 1 */}
        <Box>
          <Typography variant="body2" sx={{ fontFamily: 'monospace', fontSize: '0.85rem', color: 'var(--gl-text-secondary)' }}>
            1. Для лучшего результата используйте <strong>Chrome</strong>, <strong>Edge</strong> или <strong>Firefox</strong>. Другие браузеры могут работать некорректно.
          </Typography>
        </Box>

        {/* Step 2 */}
        <Box>
          <Typography variant="body2" sx={{ fontFamily: 'monospace', fontSize: '0.85rem', color: 'var(--gl-text-secondary)', mb: 0.5 }}>
            2. По умолчанию сканер настроен для игры со следующими параметрами:
          </Typography>
          <Box sx={{ pl: 2, display: 'flex', flexDirection: 'column', gap: 0.5 }}>
            <Typography variant="caption" sx={{ fontFamily: 'monospace', fontSize: '0.8rem', color: 'var(--gl-text-secondary)' }}>
              • РЕЖИМ ЭКРАНА: <strong>ПОЛНОЭКРАННЫЙ</strong>
            </Typography>
            <Typography variant="caption" sx={{ fontFamily: 'monospace', fontSize: '0.8rem', color: 'var(--gl-text-secondary)' }}>
              • РАЗРЕШЕНИЕ: <strong>соотношение 16:9 (1600x900, 1920x1080, 2560x1440 или 4K)</strong>
            </Typography>
            <Typography variant="caption" sx={{ fontFamily: 'monospace', fontSize: '0.8rem', color: 'var(--gl-text-secondary)' }}>
              • МАСШТАБ ИНТЕРФЕЙСА: <strong>1.00</strong>
            </Typography>
            <Typography variant="caption" sx={{ fontFamily: 'monospace', fontSize: '0.8rem', color: 'var(--gl-text-secondary)' }}>
              • Отображение владельца предмета отключено. Выполните команду{' '}
              <code style={{ backgroundColor: 'var(--gl-input-bg)', padding: '2px 6px', borderRadius: '3px', border: '1px solid var(--gl-surface-hover)', color: 'var(--gl-primary)' }}>
                inventory.show_item_ownership false
              </code>{' '}
              в консоли Rust, чтобы отключить его.
            </Typography>
            <Typography variant="caption" sx={{ fontFamily: 'monospace', fontSize: '0.8rem', color: 'var(--gl-text-secondary)' }}>
              • РЕЖИМ NVIDIA REFLEX: <strong>ON + BOOST</strong>. Не даёт игре замедлять фоновый захват экрана. Введите в консоли (F1):{' '}
              <code style={{ backgroundColor: 'var(--gl-input-bg)', padding: '2px 6px', borderRadius: '3px', border: '1px solid var(--gl-surface-hover)', color: 'var(--gl-primary)' }}>
                graphics.reflexmode 2
              </code>
            </Typography>
            <Box
              component="img"
              src="./img/Nvidia-Reflex.png"
              alt="NVIDIA Reflex Mode : ON + BOOST"
              sx={{
                width: '100%',
                maxWidth: 420,
                height: 'auto',
                borderRadius: '4px',
                border: '1px solid rgba(255, 255, 255, 0.15)',
                my: 0.5,
                objectFit: 'contain'
              }}
              onError={(e) => { (e.target as HTMLElement).style.display = 'none'; }}
            />
            <Typography variant="caption" sx={{ fontFamily: 'monospace', fontSize: '0.8rem', color: 'var(--gl-text-secondary)' }}>
              • Режим <strong>HDR</strong> в Windows не поддерживается.
            </Typography>
          </Box>
        </Box>

        {/* Step 3 */}
        <Box>
          <Typography variant="body2" sx={{ fontFamily: 'monospace', fontSize: '0.85rem', color: 'var(--gl-text-secondary)', mb: 1 }}>
            3. <strong style={{ color: 'var(--gl-primary)' }}>[НОВОЕ!]</strong> Если вы хотите запустить сканер с другим соотношением сторон или настройками Rust, включите сканирование и настройте области экрана через значок шестерёнки ⚙. При правильной настройке появится такой предпросмотр:
          </Typography>
          <Box sx={{ display: 'flex', justifyContent: 'center', py: 1 }}>
            <SaplingGeneRepr sapling={SAMPLE_SCAN_SAPLING} size="medium" showConnectors={true} />
          </Box>
        </Box>

        {/* Step 4 */}
        <Box>
          <Typography variant="body2" sx={{ fontFamily: 'monospace', fontSize: '0.85rem', color: 'var(--gl-text-secondary)', mb: 0.5 }}>
            4. После запуска сканирования выведите гены на экран одним из способов:
          </Typography>
          <Box sx={{ pl: 2, display: 'flex', flexDirection: 'column', gap: 0.5 }}>
            <Typography variant="caption" sx={{ fontFamily: 'monospace', fontSize: '0.8rem', color: 'var(--gl-text-secondary)' }}>
              • нажмите на растение в инвентаре или хранилище;
            </Typography>
            <Typography variant="caption" sx={{ fontFamily: 'monospace', fontSize: '0.8rem', color: 'var(--gl-text-secondary)' }}>
              • посмотрите на посаженное растение.
            </Typography>
          </Box>
          <Typography variant="caption" sx={{ fontFamily: 'monospace', fontSize: '0.8rem', color: 'var(--gl-text-muted)', display: 'block', mt: 0.75 }}>
            Сканирование каждого растения занимает около секунды.
          </Typography>
        </Box>

        {/* Step 5 */}
        <Box>
          <Typography variant="body2" sx={{ fontFamily: 'monospace', fontSize: '0.85rem', color: 'var(--gl-text-secondary)' }}>
            5. Готово! Если сканирование не работает, сообщите нам в Discord.
          </Typography>
        </Box>

        {/* Phone camera scanner */}
        <Box sx={{ borderTop: '1px solid var(--gl-border)', pt: 1.5 }}>
          <Typography variant="body2" sx={{ fontFamily: 'monospace', fontSize: '0.85rem', color: 'var(--gl-text-primary)', fontWeight: 700, mb: 0.5 }}>
            На телефоне: сканирование камерой <span style={{ color: 'var(--gl-primary)' }}>[БЕТА]</span>
          </Typography>
          <Typography variant="body2" sx={{ fontFamily: 'monospace', fontSize: '0.85rem', color: 'var(--gl-text-secondary)', mb: 0.5 }}>
            На компьютере рекомендуется захват экрана. На телефоне можно навести заднюю камеру на монитор с запущенным Rust. Нажмите <strong>НАЧАТЬ</strong> на баннере камеры под заголовком или выберите «Камера телефона» в меню.
          </Typography>
          <Box sx={{ pl: 2, display: 'flex', flexDirection: 'column', gap: 0.5 }}>
            <Typography variant="caption" sx={{ fontFamily: 'monospace', fontSize: '0.8rem', color: 'var(--gl-text-secondary)' }}>
              • Требуется страница <strong>HTTPS</strong> и разрешение на доступ к камере. Запрос появится только после нажатия «Открыть камеру».
            </Typography>
            <Typography variant="caption" sx={{ fontFamily: 'monospace', fontSize: '0.8rem', color: 'var(--gl-text-secondary)' }}>
              • Все шесть генов должны быть видны, находиться в фокусе и не бликовать. Лучше всего подходит альбомная ориентация.
            </Typography>
            <Typography variant="caption" sx={{ fontFamily: 'monospace', fontSize: '0.8rem', color: 'var(--gl-text-secondary)' }}>
              • Держите телефон почти напротив монитора — поддерживается угол примерно до <strong>35°</strong>.
            </Typography>
            <Typography variant="caption" sx={{ fontFamily: 'monospace', fontSize: '0.8rem', color: 'var(--gl-text-secondary)' }}>
              • Кадры камеры обрабатываются на вашем устройстве. Изображения не загружаются и не сохраняются.
            </Typography>
            <Typography variant="caption" sx={{ fontFamily: 'monospace', fontSize: '0.8rem', color: 'var(--gl-text-muted)' }}>
              • Рамка автоматически находит строку генов — калибровка не требуется. Если видны две строки, нажмите на нужную.
            </Typography>
          </Box>
        </Box>
      </DialogContent>

      <DialogActions sx={{ p: '12px 24px', display: 'flex', justifyContent: 'flex-end', gap: 1.5, borderTop: '1px solid var(--gl-border)' }}>
        <Button
          onClick={() => setIsScannerGuideOpen(false)}
          sx={{
            color: 'var(--gl-text-muted)',
            fontWeight: 700,
            fontFamily: 'monospace',
            '&:hover': { color: 'var(--gl-text-primary)', backgroundColor: 'transparent' }
          }}
        >
          ЗАКРЫТЬ
        </Button>

        <Button
          variant="contained"
          onClick={handleStartScan}
          sx={{
            backgroundColor: 'var(--gl-primary)',
            color: 'var(--gl-on-accent)',
            fontWeight: 800,
            fontFamily: 'monospace',
            px: 2.5,
            '&:hover': { backgroundColor: 'var(--gl-primary-hover)' }
          }}
        >
          SCAN
        </Button>
      </DialogActions>
    </Dialog>
  );
};
