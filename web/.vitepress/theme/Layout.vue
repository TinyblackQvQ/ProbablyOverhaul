<script setup>
import DefaultTheme from 'vitepress/theme'
import HoverCard from './HoverCard.vue'
import MermaidViewer from './MermaidViewer.vue'
import ApiStyleToggle from './ApiStyleToggle.vue'

const { Layout } = DefaultTheme
</script>

<template>
  <Layout>
    <template #sidebar-nav-before>
      <ApiStyleToggle />
    </template>
    <template #layout-bottom>
      <HoverCard />
      <MermaidViewer />
    </template>
  </Layout>
</template>
