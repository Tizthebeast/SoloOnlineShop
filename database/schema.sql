-- SKEDREN shop schema + sample data. Run this against an empty PostgreSQL database.
CREATE TABLE IF NOT EXISTS categories (
    id SERIAL PRIMARY KEY,
    name VARCHAR(80) NOT NULL UNIQUE
);

CREATE TABLE IF NOT EXISTS brands (
    id SERIAL PRIMARY KEY,
    name VARCHAR(80) NOT NULL UNIQUE
);

CREATE TABLE IF NOT EXISTS products (
    id SERIAL PRIMARY KEY,
    category_id INT NOT NULL REFERENCES categories(id),
    brand_id INT NOT NULL REFERENCES brands(id),
    name VARCHAR(160) NOT NULL,
    description TEXT NOT NULL,
    price NUMERIC(10,2) NOT NULL CHECK (price >= 0),
    stock INT NOT NULL DEFAULT 0 CHECK (stock >= 0),
    sales_count INT NOT NULL DEFAULT 0 CHECK (sales_count >= 0),
    image_url VARCHAR(240) NOT NULL,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE TABLE IF NOT EXISTS product_reviews (
    id SERIAL PRIMARY KEY,
    product_id INT NOT NULL REFERENCES products(id) ON DELETE CASCADE,
    reviewer_name VARCHAR(100) NOT NULL,
    rating INT NOT NULL CHECK (rating BETWEEN 1 AND 5),
    review_text TEXT NOT NULL,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE TABLE IF NOT EXISTS carts (
    id UUID PRIMARY KEY,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE TABLE IF NOT EXISTS cart_items (
    cart_id UUID NOT NULL REFERENCES carts(id) ON DELETE CASCADE,
    product_id INT NOT NULL REFERENCES products(id),
    quantity INT NOT NULL CHECK (quantity > 0),
    unit_price NUMERIC(10,2) NOT NULL CHECK (unit_price >= 0),
    PRIMARY KEY (cart_id, product_id)
);

CREATE TABLE IF NOT EXISTS orders (
    id SERIAL PRIMARY KEY,
    cart_id UUID NOT NULL,
    total_amount NUMERIC(10,2) NOT NULL CHECK (total_amount >= 0),
    status VARCHAR(30) NOT NULL DEFAULT 'DemoCompleted',
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE TABLE IF NOT EXISTS order_items (
    id SERIAL PRIMARY KEY,
    order_id INT NOT NULL REFERENCES orders(id) ON DELETE CASCADE,
    product_id INT REFERENCES products(id),
    product_name VARCHAR(160) NOT NULL,
    quantity INT NOT NULL CHECK (quantity > 0),
    unit_price NUMERIC(10,2) NOT NULL CHECK (unit_price >= 0)
);

CREATE INDEX IF NOT EXISTS ix_products_category ON products(category_id);
CREATE INDEX IF NOT EXISTS ix_products_brand ON products(brand_id);
CREATE INDEX IF NOT EXISTS ix_products_created ON products(created_at DESC);
CREATE INDEX IF NOT EXISTS ix_reviews_product ON product_reviews(product_id);
CREATE INDEX IF NOT EXISTS ix_cart_items_cart ON cart_items(cart_id);

INSERT INTO categories (id, name) VALUES
 (1, 'Electronics'), (2, 'Audio'), (3, 'Home'), (4, 'Accessories'), (5, 'Office')
ON CONFLICT (id) DO NOTHING;
INSERT INTO brands (id, name) VALUES
 (1, 'SKEDREN'), (2, 'Aster'), (3, 'Forma'), (4, 'Orbit'), (5, 'Common Goods')
ON CONFLICT (id) DO NOTHING;

INSERT INTO products (id, category_id, brand_id, name, description, price, stock, sales_count, image_url, created_at) VALUES
 (1,1,1,'Pulse Wireless Mouse','Quiet wireless mouse with adjustable sensitivity.',24.99,18,142,'/images/product-01.jpg',NOW()-INTERVAL '1 day'),
 (2,1,2,'Arc Mechanical Keyboard','Compact mechanical keyboard with tactile keys.',89.00,9,96,'/images/product-02.jpg',NOW()-INTERVAL '2 days'),
 (3,2,4,'Echo Bluetooth Speaker','Portable speaker with clear, room-filling sound.',59.50,14,121,'/images/product-03.jpg',NOW()-INTERVAL '3 days'),
 (4,2,1,'Studio Over-Ear Headphones','Comfortable headphones for work and travel.',119.99,7,88,'/images/product-04.jpg',NOW()-INTERVAL '4 days'),
 (5,1,3,'Nova USB-C Hub','Seven-port hub for your laptop workspace.',42.00,21,75,'/images/product-05.jpg',NOW()-INTERVAL '5 days'),
 (6,3,5,'Glow Desk Lamp','Dimmable desk lamp with a warm light setting.',36.00,16,63,'/images/product-06.jpg',NOW()-INTERVAL '6 days'),
 (7,4,2,'Metro Everyday Backpack','Weather-resistant backpack with laptop sleeve.',74.95,11,110,'/images/product-07.jpg',NOW()-INTERVAL '7 days'),
 (8,5,3,'Grid Hardcover Notebook','Lay-flat notebook with  dotted pages.',12.50,40,205,'/images/product-08.jpg',NOW()-INTERVAL '8 days'),
 (9,4,4,'Orbit Stainless Bottle','Double-wall insulated bottle, 600 ml.',28.00,25,132,'/images/product-09.jpg',NOW()-INTERVAL '9 days'),
 (10,3,5,'Soft Knit Throw','Textured cotton-blend throw for your sofa.',49.00,8,47,'/images/product-10.jpg',NOW()-INTERVAL '10 days'),
 (11,1,2,'Aster Fitness Watch','Daily activity tracking and notification support.',99.00,6,154,'/images/product-11.jpg',NOW()-INTERVAL '11 days'),
 (12,2,4,'Air Mini Earbuds','Small wireless earbuds with a charging case.',64.00,19,173,'/images/product-12.jpg',NOW()-INTERVAL '12 days'),
 (13,5,1,'Lift Laptop Stand','Aluminium stand for a more comfortable desk setup.',39.99,13,91,'/images/product-13.jpg',NOW()-INTERVAL '13 days'),
 (14,3,3,'Stoneware Coffee Set','Two handmade-look ceramic cups.',32.00,17,58,'/images/product-14.jpg',NOW()-INTERVAL '14 days'),
 (15,4,5,'Cable Organizer Kit','Reusable clips and ties for tidy cables.',9.99,50,231,'/images/product-15.jpg',NOW()-INTERVAL '15 days'),
 (16,1,1,'View 24 Monitor','Full HD monitor for work and everyday use.',179.00,5,69,'/images/product-16.jpg',NOW()-INTERVAL '16 days'),
 (17,5,2,'Focus Timer','Simple visual timer for focused work sessions.',19.00,22,84,'/images/product-17.jpg',NOW()-INTERVAL '17 days'),
 (18,3,4,'Breeze Table Fan','Quiet compact fan with three speed settings.',44.00,10,57,'/images/product-18.jpg',NOW()-INTERVAL '18 days'),
 (19,4,3,'Leather Card Holder','Slim card holder with a minimal profile.',22.00,30,102,'/images/product-19.jpg',NOW()-INTERVAL '19 days'),
 (20,2,5,'Wave USB Microphone','Plug-and-play microphone for calls and recording.',79.00,4,77,'/images/product-20.jpg',NOW()-INTERVAL '20 days')
ON CONFLICT (id) DO NOTHING;

INSERT INTO product_reviews (product_id, reviewer_name, rating, review_text)
SELECT p.id,
       CASE WHEN p.id % 3 = 0 THEN 'Jamie' WHEN p.id % 3 = 1 THEN 'Taylor' ELSE 'Morgan' END,
       CASE WHEN p.id % 5 = 0 THEN 4 WHEN p.id % 4 = 0 THEN 5 ELSE 4 END,
       'Good quality and works as expected.'
FROM products p
WHERE NOT EXISTS (SELECT 1 FROM product_reviews r WHERE r.product_id = p.id);

-- Keep serial sequences correct after inserting explicit IDs.
SELECT setval(pg_get_serial_sequence('categories','id'), GREATEST((SELECT MAX(id) FROM categories), 1));
SELECT setval(pg_get_serial_sequence('brands','id'), GREATEST((SELECT MAX(id) FROM brands), 1));
SELECT setval(pg_get_serial_sequence('products','id'), GREATEST((SELECT MAX(id) FROM products), 1));
