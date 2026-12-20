import React from 'react';
import { Box } from '@mui/material';
import { LivestockAnimal, animalKindLabel } from '../../domain/livestock/animal.ts';
import { currentCondition } from '../../domain/livestock/pricing.ts';

/**
 * Portraits and product icons, from the game's own art, shipped under
 * public/img/livestock.
 */

export type LivestockPortrait = 'cow' | 'bull' | 'calf' | 'sheep' | 'lamb';

export function portraitFor(animal: LivestockAnimal): LivestockPortrait {
  // Young until an hour old; otherwise the adult of its kind.
  const young = currentCondition(animal).isBaby === true;
  if (animal.species === 'sheep') return young ? 'lamb' : 'sheep';
  if (young) return 'calf';
  return animal.sex === 'male' ? 'bull' : 'cow';
}

/** Локализованное название вида животного для интерфейса. */
export function kindLabel(animal: LivestockAnimal): string {
  if (currentCondition(animal).isBaby) return animal.species === 'sheep' ? 'Ягнёнок' : 'Телёнок';
  const label = animalKindLabel(animal.species, animal.sex);
  const labels: Record<string, string> = {
    Bull: 'Бык', Cow: 'Корова', Cattle: 'КРС', Ram: 'Баран', Ewe: 'Овца', Sheep: 'Овцы'
  };
  return labels[label] ?? label;
}

export const AnimalPortrait: React.FC<{ animal: LivestockAnimal; size?: number }> = ({ animal, size = 40 }) => (
  <Box
    component="img"
    src={`./img/livestock/${portraitFor(animal)}.webp`}
    alt={kindLabel(animal)}
    sx={{
      width: size,
      height: size,
      flex: 'none',
      borderRadius: '6px',
      objectFit: 'cover',
      backgroundColor: 'var(--gl-item-slot-bg)',
      border: '1px solid var(--gl-border)'
    }}
  />
);

export const ProductIcon: React.FC<{ name: 'milk' | 'wool' | 'dung' | 'scrap'; size?: number }> = ({ name, size = 18 }) => (
  <Box
    component="img"
    src={`./img/livestock/${name === 'dung' ? 'horsedung' : name}.webp`}
    alt=""
    aria-hidden
    sx={{ width: size, height: size, flex: 'none', objectFit: 'contain' }}
  />
);
