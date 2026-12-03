# Ручне розгортання (Lab 10)

```bash
docker build -t platform/catalog-api:latest -f Services/Catalog/Catalog.Api/Dockerfile .
docker build -t platform/gateway:latest -f Platform.ApiGateway/Dockerfile .
# секрети НЕ зберігаються в репозиторії:
kubectl create secret generic platform-secrets \
  --from-literal=ConnectionStrings__CatalogDb="..." \
  --from-literal=ConnectionStrings__OrdersDb="..." \
  --from-literal=ConnectionStrings__ReviewsDb="..." \
  --from-literal=ConnectionStrings__rabbitmq="..." \
  --from-literal=Jwt__SecretKey="..."
kubectl apply -f deploy/k8s/
kubectl get pods,svc
kubectl port-forward svc/gateway 5000:80
```
Деплойменти мають replicas: 2, проби livenessProbe `/health/live` і readinessProbe `/health/ready`
(ендпоінти з ServiceDefaults мапляться в усіх середовищах, не лише Development).
