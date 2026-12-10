# ─────────────────────────────────────────────
# Stage 1: Build
# ─────────────────────────────────────────────
FROM node:20-alpine AS build
WORKDIR /app

# 1. Accept the build argument FIRST
ARG VITE_API_BASE_URL=http://localhost:5000
ENV VITE_API_BASE_URL=$VITE_API_BASE_URL

COPY package*.json ./
RUN npm ci

COPY . .

# 2. Now Vite will see the environment variable when it builds
RUN npm run build

# ─────────────────────────────────────────────
# Stage 2: Serve with nginx
# ─────────────────────────────────────────────
FROM nginx:alpine AS runtime

COPY --from=build /app/dist /usr/share/nginx/html
# The official image fills ${VARS} in /etc/nginx/templates/** from the container environment at start-up
# and writes the result to /etc/nginx/conf.d/. Only variables that are set are substituted, so nginx's own $uri stays intact.
ENV API_ORIGIN=http://localhost:5000
# Origins product images may load from (CSP img-src). Empty keeps https: (any https host); see 15-image-origins.envsh.
ENV IMAGE_ORIGINS=""
COPY nginx/15-image-origins.envsh /docker-entrypoint.d/15-image-origins.envsh
# The entrypoint only sources .envsh files that are executable.
RUN chmod +x /docker-entrypoint.d/15-image-origins.envsh
COPY nginx/default.conf.template /etc/nginx/templates/default.conf.template
COPY nginx/snippets/security-headers.conf.template /etc/nginx/templates/snippets/security-headers.conf.template

EXPOSE 80

CMD [ "nginx", "-g", "daemon off;" ]