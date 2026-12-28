export const useRoutingHelper = () => {
  const chain = useChainState();
  const localePath = useLocalePath();
  const config = useRuntimeConfig();

  const chainPath = (input: string) => {
    return localePath(`/${chain.value || config.public.chainDefault}${input}`);
  };

  return { chainPath };
};