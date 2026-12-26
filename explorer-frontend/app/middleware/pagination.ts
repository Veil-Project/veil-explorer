export default defineNuxtRouteMiddleware((to) => {
  const page = to.params.page;
  const sort = to.params.sort;
  const invalidPage = page != null && page !== ""
    && (typeof page !== "string" || !/^[1-9]\d*$/.test(page) || !Number.isSafeInteger(Number(page)));
  const invalidSort = sort != null && sort !== ""
    && (typeof sort !== "string" || !/^(?:asc|desc)$/i.test(sort));

  if (invalidPage || invalidSort)
    return abortNavigation(createError({ statusCode: 404, statusMessage: "Invalid pagination" }));
});