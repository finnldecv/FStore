import { Alert, Row, Col, Spinner, InputGroup, Form, Pagination } from 'react-bootstrap';
import { useQuery } from '@tanstack/react-query';
import { useSearchParams } from 'react-router-dom';
import { getCategories, getProducts } from '../../api/catalog';
import { DEFAULT_SORT, PRODUCT_SORTS } from './sort';
import type { ProductSort } from '../../api/catalog';
import { usePageTitle } from '../../shared/usePageTitle';
import { ProductCard } from './ProductCard';
import { useCallback, useState } from 'react';
import { useDebounce } from 'use-debounce';
import { PriceRangeFilter } from './PriceRangeFilter';

const parseSort = (value: string | null): ProductSort =>
  PRODUCT_SORTS.find((s) => s.value === value)?.value ?? DEFAULT_SORT;

export const ProductListPage = () => {
  usePageTitle('Products', 'Browse every product in the FStore catalogue. Filter by category and price, and sort by price or name.');
  const [searchParams, setSearchParams] = useSearchParams();
  // The sort lives in the URL so a sorted view survives a reload and can be linked.
  const sort = parseSort(searchParams.get('sort'));
  const [searchTerm, setSearchTerm] = useState('');
  const [selectedCategory, setSelectedCategory] = useState('');
  const [priceRange, setPriceRange] = useState<{ min: number, max: number }>({ min: 0, max: 2500 });
  const [currentPage, setCurrentPage] = useState(1);
  const [debouncedSearch] = useDebounce(searchTerm, 300);
  const { data: categories } = useQuery({
    queryKey: ['categories'],
    queryFn: getCategories,
  });

  const { data, isLoading, error } = useQuery({
    queryKey: ['products', debouncedSearch, selectedCategory, priceRange, currentPage, sort],
    queryFn: () => getProducts(debouncedSearch, selectedCategory, priceRange.min, priceRange.max, currentPage, 12, sort),
  });

  const handleSearchChange = (e: React.ChangeEvent<HTMLInputElement>) => {
    setSearchTerm(e.target.value)
    setCurrentPage(1);
  };

  const handleSortChange = (e: React.ChangeEvent<HTMLSelectElement>) => {
    const next = parseSort(e.target.value);
    setSearchParams((prev) => {
      const params = new URLSearchParams(prev);
      if (next === DEFAULT_SORT) params.delete('sort');
      else params.set('sort', next);
      return params;
    }, { replace: true });
    setCurrentPage(1);
  };

  const handleCategoryChange = (categoryId: string) => {
    setSelectedCategory(categoryId);
    setCurrentPage(1);
  }

  const handlePriceChange = useCallback((min: number, max: number) => {
    setPriceRange({ min, max });
    setCurrentPage(1);
  }, []);

  const paginationItems = [];
  if (data) {
    for (let number = 1; number <= data.totalPages; number++)
      paginationItems.push(
        <Pagination.Item
          key={number}
          active={number === currentPage}
          onClick={() => {
            setCurrentPage(number);
            window.scrollTo(0, 0);
          }}
        >
          {number}
        </Pagination.Item>
      );
  }
  return (
    <div>
      {/* ─── Top Header ─── */}
      <div className="d-flex flex-column flex-md-row justify-content-between align-items-md-center mb-3 gap-3">
        <div>
          <h1 className="mb-0">Products</h1>
          {data && (
            <span className="text-muted">
              {data.totalCount} {data.totalCount === 1 ? 'item' : 'items'} found.
            </span>
          )}
        </div>

        <InputGroup style={{ maxWidth: '400px' }}>
          <InputGroup.Text>
            <i className="fa-solid fa-magnifying-glass" aria-hidden="true"></i>
          </InputGroup.Text>
          <Form.Control
            type="text"
            aria-label="Search products"
            placeholder="Search products..."
            value={searchTerm}
            onChange={handleSearchChange}
          />
        </InputGroup>
      </div>

      {/* ─── Category pills ─── */}
      <div className="chip-row mb-4" role="group" aria-label="Categories">
        <button
          type="button"
          className={`chip ${selectedCategory === '' ? 'active' : ''}`}
          aria-pressed={selectedCategory === ''}
          onClick={() => handleCategoryChange('')}
        >
          All
        </button>
        {categories?.map((cat) => (
          <button
            key={cat.id}
            type="button"
            className={`chip ${selectedCategory === cat.id ? 'active' : ''}`}
            aria-pressed={selectedCategory === cat.id}
            onClick={() => handleCategoryChange(cat.id)}
          >
            {cat.name}
          </button>
        ))}
      </div>

      <div className="d-flex justify-content-end align-items-center gap-2 mb-3">
        <label htmlFor="product-sort" className="text-muted mb-0">Sort by</label>
        <Form.Select id="product-sort" className="sort-select" value={sort} onChange={handleSortChange}>
          {PRODUCT_SORTS.map((o) => (
            <option key={o.value} value={o.value}>{o.label}</option>
          ))}
        </Form.Select>
      </div>

      <Row>
        {/* ─── Left Sidebar (Filters) ─── */}
        <Col lg={3} className="mb-4">
          <div className="panel">
            <h2 className="h5 mb-3">Price Range</h2>
            <PriceRangeFilter
              min={0}
              max={2500}
              onChange={handlePriceChange}
            />
          </div>
        </Col>

        {/* ─── Right Main Area (Products) ─── */}
        <Col lg={9}>
          {isLoading && (
            <div className="text-center py-5">
              <Spinner animation="border" role="status" />
              <p className="mt-2 text-muted">Loading products...</p>
            </div>
          )}

          {error && (
            <Alert variant="danger">
              Failed to load products: {(error as Error).message}
            </Alert>
          )}

          {data?.items && data.items.length === 0 && (
            <Alert variant="info">
              No products found matching your criteria.
            </Alert>
          )}

          {data?.items && data.items.length > 0 && (
            <>
              <Row xs={1} sm={2} xl={3} className="g-4">
                {data.items.map((product) => (
                  <Col key={product.id}>
                    <ProductCard product={product} />
                  </Col>
                ))}
              </Row>

              {/* ─── Pagination ─── */}
              {data.totalPages > 1 && (
                <div className="d-flex justify-content-center mt-5">
                  <Pagination>
                    <Pagination.Prev
                      disabled={!data.hasPreviousPage}
                      onClick={() => {
                        setCurrentPage(currentPage - 1);
                        window.scrollTo(0, 0);
                      }}
                    />
                    {paginationItems}
                    <Pagination.Next
                      disabled={!data.hasNextPage}
                      onClick={() => {
                        setCurrentPage(currentPage + 1);
                        window.scrollTo(0, 0);
                      }}
                    />
                  </Pagination>
                </div>
              )}
            </>
          )}
        </Col>
      </Row>
    </div>
  );
}