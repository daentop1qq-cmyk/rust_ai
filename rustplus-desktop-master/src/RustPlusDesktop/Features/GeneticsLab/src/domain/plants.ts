/** Растения по категориям и в том порядке, в котором они отображаются в списках. */
export const PLANT_GROUPS: { title: string; plants: string[] }[] = [
  { title: 'Культуры', plants: ['hemp', 'corn', 'potato', 'pumpkin', 'wheat'] },
  { title: 'Ягоды', plants: ['red-berry', 'blue-berry', 'yellow-berry', 'green-berry', 'white-berry', 'mixed-berry'] },
  { title: 'Цветы', plants: ['sunflower', 'rose', 'orchid'] }
];

export const PLANT_ORDER = PLANT_GROUPS.flatMap((g) => g.plants);

/** Показывает русское название растения, не меняя его внутренний идентификатор. */
const PLANT_LABELS: Record<string, string> = {
  hemp: 'Конопля', corn: 'Кукуруза', potato: 'Картофель', pumpkin: 'Тыква', wheat: 'Пшеница',
  'red-berry': 'Красная ягода', 'blue-berry': 'Синяя ягода', 'yellow-berry': 'Жёлтая ягода',
  'green-berry': 'Зелёная ягода', 'white-berry': 'Белая ягода', 'mixed-berry': 'Смешанная ягода',
  sunflower: 'Подсолнух', rose: 'Роза', orchid: 'Орхидея'
};
export const plantLabel = (plant: string) => PLANT_LABELS[plant] ?? plant.replace(/-/g, ' ');
