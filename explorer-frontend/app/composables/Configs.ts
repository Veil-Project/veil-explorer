export interface ApiEntry {
  name: string;
  path: string;
}

export const parseApiString = (lookForChain: string, defaultChain: string, chainApis: Array<ApiEntry>) => {
  const selectedChain = chainApis.find(api => api.name === lookForChain);
  if (selectedChain)
    return selectedChain.path;

  const fallbackChain = chainApis.find(api => api.name === defaultChain);
  if (fallbackChain)
    return fallbackChain.path;

  // log error?
  return "";
};

export const useConfigs = () => {
  const config = useRuntimeConfig();
  const chain = useChainState();

  const defaultChain = config.public.chainDefault as string;
  const selectedChain = chain.value;

  const getApiPath = (): string => parseApiString(selectedChain, defaultChain, config.public.chainApis as Array<ApiEntry>);

  return { getApiPath };
};