# The frontend image: the page that Vite builds, served by nginx. Build context: frontend/ (see docker-compose.yml).
FROM node:26-alpine AS build
WORKDIR /src

# Install from the lock file alone, so that a change in the code does not download the packages again.
COPY package.json package-lock.json ./
RUN npm ci

# The build first generates the API client from the committed openapi.json, so no API has to run.
COPY . .
RUN npm run build

# nginx as a non-root user; it listens on port 8080.
FROM nginx/nginx-unprivileged:1.30-alpine
COPY nginx.conf /etc/nginx/conf.d/default.conf
COPY --from=build /src/dist /usr/share/nginx/html
