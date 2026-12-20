import { render, screen } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { describe, expect, it } from 'vitest';
import { DataTable } from '@/components/ui';

interface Row { id: number; name: string }
const rows = (count: number): Row[] => Array.from({ length: count }, (_, index) => ({ id: index + 1, name: `Fila ${index + 1}` }));

function renderTable(pageRows: Row[], totalCount: number) {
  render(
    <MemoryRouter>
      <DataTable<Row> label="Lista" rows={pageRows} rowKey={(row) => row.id}
        columns={[{ key: 'name', header: 'Nombre', cell: (row) => row.name }]}
        pagination={{ page: 2, pageSize: 10, totalCount, onPageChange: () => {} }} />
    </MemoryRouter>,
  );
  return screen.getByRole('table', { name: 'Lista' }).closest('.sx-table-scroll')!.parentElement as HTMLElement;
}

describe('DataTable page reserve', () => {
  it('keeps a short last page at a full page height without filler rows', () => {
    const body = renderTable(rows(2), 12);
    // 10 rows × 57px plus the 41px header.
    expect(body.style.minHeight).toBe('611px');
    expect(screen.getAllByRole('row')).toHaveLength(3);
  });

  it('reserves no space when the list fits in one page', () => {
    const body = renderTable(rows(2), 2);
    expect(body.style.minHeight).toBe('');
  });
});
